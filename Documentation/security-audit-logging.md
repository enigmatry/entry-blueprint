# Design: tamper-resistant security audit logging

Status: accepted, implemented in BP-1695
Addresses: security finding on `ISecurityLogger<T>` / `SecuritySerilog` (OWASP Top 10:2025 A09 – Security Logging and Alerting Failures)

## 1. Problem

The dedicated security audit logger (`ISecurityLogger<T>` → `SecuritySerilog`) had three problems:

1. **Tamperable.** It wrote with Serilog `WriteTo` to a rolling file on the App Service file system. The app identity can rewrite or delete that file, so it is not an audit log (rated High).
2. **No defined retention.** It fell back to the Serilog File default (`retainedFileCountLimit: 31`), so audit files disappeared after 31 days.
3. **Silent failures.** `WriteTo` swallows sink failures, so lost events went unnoticed.

## 2. Decision

Send security events from the app straight to a custom table in a **security-owned Log Analytics workspace**, using the **Azure Monitor Logs Ingestion API** (DCR-based, Entra-authenticated). The app identity can append rows only. It cannot read, change or delete them.

We chose this over a SQL outbox or ledger table to keep complexity down. The trade-off: an action and its audit event are not atomic, so failures and gaps are made visible instead (section 6).

```
Api / Scheduler (managed identity)
   │  Logs Ingestion API (Monitoring Metrics Publisher on the DCR only)
   ▼
DCR ──► SecurityAudit_CL  (security-owned Log Analytics workspace)
            ├──► Scheduled query alert rules ──► action group
            └──► Workspace data export ──► storage account with version-level immutability (WORM)

App ──► local file via AuditTo.File: secondary copy only, explicit retention; the only store when ingestion is not configured
```

## 3. Azure resources (`infra/security-audit/main.bicep`)

All of these live in a resource group owned by the security team, **outside** the reach of the app's CI/CD service principal. The Bicep is not part of the app pipelines.

| Resource | Notes |
|---|---|
| Log Analytics workspace | Dedicated to security audit. CanNotDelete lock. Nobody holds the Data Purger role in normal operation. |
| Custom table `SecurityAudit_CL` | Analytics plan, `retentionInDays` and `totalRetentionInDays` from parameters. Schema in section 4. |
| Data collection rule (DCR) | `kind: Direct`, so it has its own logs ingestion endpoint and no DCE is needed. Input stream `Custom-SecurityAudit`, output to `SecurityAudit_CL`. |
| Role assignments | Each app managed identity → **Monitoring Metrics Publisher**, scoped to **the DCR only**. No roles on the workspace. |
| Reader access | Security reader group → Log Analytics Reader scoped to the `SecurityAudit_CL` table. The app team has no read access by default. |
| Workspace data export rule | Exports `SecurityAudit_CL` to the storage account below. |
| Storage account | **Account-level (version-level) immutability** with protected append writes, retention from `wormRetentionInDays`, locked by `lockImmutabilityPolicy` (true for production only: locking is irreversible). CanNotDelete lock. Account level instead of the container level the first draft proposed, because data export creates its own `am-*` container. |
| Alert rules + action group | Section 7. |

Deploy (per environment, by the security team):

```sh
az deployment group create \
  --resource-group <security-audit-resource-group> \
  --parameters infra/security-audit/main.nonprod.bicepparam
```

Its outputs `ingestionEndpoint` and `dcrImmutableId` become the Web Deploy parameters **Security Audit Ingestion Endpoint** and **Security Audit DCR Immutable Id** of the Api and the Scheduler (`Deployment/publish-web-profile-*.proj`). While they are empty, the apps write the audit file only.

## 4. Event schema (`SecurityAudit_CL`)

| Column | Type | Notes |
|---|---|---|
| TimeGenerated | datetime | UTC, set by the app when the event occurs |
| EventId | string | GUID |
| EventType | string | `Authentication`, `Authorization`, `AccountChange`, `DataChange`, `Security`, `Heartbeat` |
| Action | string | e.g. `UserUpdated`, or the writing class (`SecurityLoggingJwtBearerEvents`) for template events |
| Outcome | string | `Success` / `Failure` |
| ActorId | string | Entra object id of the user. Never passwords or tokens. |
| ActorType | string | `User` / `Service` / `Anonymous` |
| TargetType | string | |
| TargetId | string | |
| SourceIp | string | |
| UserAgent | string | |
| CorrelationId | string | Trace id |
| AppInstance | string | `WEBSITE_INSTANCE_ID` / machine name |
| Details | dynamic | Rendered message, level, source class, template properties, exception type and message (no stack trace) |

## 5. Application (`Infrastructure/Api/Logging/SecurityAudit/`)

`ISecurityLogger<T>` is unchanged, so its call sites are too. Serilog stays the front end: it renders the message template and adds `SourceContext`. `AppAddSecurityAudit` (called by the Api and the Scheduler) registers the pipeline from the `SecurityAudit` configuration section.

- **Mapping** (`AuditEventMapper`): template events are mapped generically. `EventType` follows from the writing class, `Outcome` from the level (warning and above is `Failure`), `Action` from an `EventName` property or the class name; actor and client columns come from the HTTP context (`AuditEventContext`), `Service` when there is none.
- **Two write paths:**
  - **Privileged events** (`IAuditEventWriter`, **fail closed**): the auditing domain-event handler awaits the upload for events with `IsPrivileged` (user created/updated, which covers role and status changes). Domain events are published inside the command's transaction before it commits, so a failed write fails the command and rolls it back.
  - **Everything else** (`ISecurityLogger<T>`, **fail open**): the `AuditEventBufferSink` puts events on a bounded channel; `AuditEventUploadWorker` uploads them in batches with exponential backoff. When the buffer is full, a writer waits `EnqueueTimeout`, then drops the event and increments `audit.dropped`.
- **Shutdown**: `StopAsync` completes the buffer and drains it until the host's shutdown timeout.
- **Heartbeat**: every `HeartbeatInterval` (5 minutes) per instance, an event with `EventType = Heartbeat`.
- **Telemetry**: meter `Enigmatry.Entry.Blueprint.SecurityAudit` with counters `audit.sent`, `audit.failed`, `audit.dropped` and gauge `audit.queue_depth`, through the normal OpenTelemetry pipeline (not the audit table).
- **Health check** (Api, `security-audit`): Degraded while the last upload failed or the buffer holds more than `DegradedQueueDepth` events.
- **Local file**: `SecuritySerilog` writes with `AuditTo.File` (throws on failure), `retainedFileTimeLimit` 90 days and no file count limit. It is **not** the audit record. Without ingestion configuration (development, tests, template users without the Azure resources) it is the only store, and privileged events are written there (`FileAuditEventWriter`).

## 6. Failure semantics

| Situation | Behaviour |
|---|---|
| Privileged event write fails | The command fails, its transaction rolls back, the error is logged to operational telemetry. |
| High-volume upload fails | Retry with backoff; `audit.failed` increments; the health check reports Degraded; the alert fires. |
| Buffer full | Brief wait, then drop; `audit.dropped` increments; the alert fires. |
| Process crash | Buffered events can be lost (accepted). The silence alert detects it. |
| App stops reporting entirely | The workspace-side silence alert fires, independent of the app. |
| Audit file write fails | `AuditTo` throws into the caller, so the request fails. |

Known gaps, accepted for now:

- **Duplicates on SQL retries.** The EF execution strategy re-runs the whole command on a transient SQL error, including its domain-event handlers, so a privileged event can be stored twice with different `EventId`s.
- **Audit without commit.** A privileged event is uploaded before the commit; if the commit itself fails, the audit row describes a change that did not happen.
- **Scheduler jobs save outside MediatR** (`CleanOldProductsJob`), so their data is committed before their domain events are audited, and a failed audit write does not roll the data back.
- **Payloads.** `UserUpdatedDomainEvent` does not carry the old and new role or status (BP-1696).

## 7. Alerting (scheduled query rules)

Thresholds are starting points. Tune them after a baseline period. All rules evaluate every 5 minutes.

| Rule | Query | Fires when |
|---|---|---|
| Failed-login burst per source IP | `Action == "Login" and Outcome == "Failure"`, more than 10 per `SourceIp` in 5m | any row |
| Failed-login burst per account | idem, more than 5 per `ActorId` in 5m | any row |
| Access-denied spike per principal | `EventType == "Authorization" and Outcome == "Failure"`, more than 20 per `ActorId` in 5m | any row |
| Silence | `EventType == "Heartbeat"` over 15m (allows for ingestion latency) | fewer than 1 row |
| Pipeline failures (optional) | `audit.failed` / `audit.dropped` in Application Insights `customMetrics` | sum above 0 |

The login rules need `Action == "Login"` events, which the blueprint does not emit yet (authentication is delegated to Entra ID); projects that handle logins should write them.

## 8. Tests and evidence (needed to close the finding)

In the repo (`Api.Tests/CoreFeatures/SecurityAudit/`):

- A privileged domain event fails when the audit write fails; other events go to `ISecurityLogger` only.
- An ingestion write fails when the upload throws.
- A full buffer drops the event and increments `audit.dropped`.
- The worker uploads queued events, drains on stop, retries a failed upload and sends a heartbeat.
- Template events map to the schema; `Details` carries the exception type and message but no stack trace.

Manual, in a non-production environment:

- Deploy the Bicep, set the two Web Deploy parameters, trigger a 401/403 and a user update: rows arrive in `SecurityAudit_CL`, plus heartbeats.
- The app identity gets **403** when it tries to query or purge the table.
- The data export lands in the immutable storage account, and deleting or overwriting a blob is refused.
- Stopping the app fires the silence alert.

## 9. Decisions

- [x] Privileged (fail closed) events: user created and user updated.
- [x] The local file stays, as a secondary copy with 90 days retention, and as the only store without ingestion configuration.
- [ ] Retention period (interactive, total) and WORM retention: parameters, defaults 90 / 730 / 730 days for production. Check legal and compliance requirements per project.
- [ ] Which team owns the workspace and subscription, and who is in the reader group: per project.
- [ ] The action group's recipients, or routing into Sentinel: per project.
