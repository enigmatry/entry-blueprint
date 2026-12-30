# Design: tamper-resistant security audit logging

Status: accepted, implemented in BP-1695
Addresses: security finding on `ISecurityLogger<T>` / `SecuritySerilog` (OWASP Top 10:2025 A09 – Security Logging and Alerting Failures)

## 1. Problem

The dedicated security audit logger (`ISecurityLogger<T>` → `SecuritySerilog`) had three problems:

1. **Tamperable.** It wrote to a rolling file on the App Service file system. The app identity can rewrite or delete that file, so it is not an audit log (rated High).
2. **No defined retention.** It fell back to the Serilog File default (`retainedFileCountLimit: 31`), so audit files disappeared after 31 days.
3. **Silent failures.** `WriteTo` swallows sink failures, so lost events went unnoticed.

## 2. Decision

`ISecurityLogger<T>` and its callers stay as they are. The security logger gets one more Serilog sink that sends events to a custom table in a **security-owned Log Analytics workspace**, through the **Azure Monitor Logs Ingestion API** (DCR-based, Entra-authenticated). The app identity can append rows only. It cannot read, change or delete them. Failures of that sink are visible in metrics and the health check.

```
Api / Scheduler (managed identity)
   │  ISecurityLogger<T> → Serilog (built-in batching) → SecurityAuditSink
   │  Logs Ingestion API (Monitoring Metrics Publisher on the DCR only)
   ▼
DCR ──► SecurityAudit_CL  (security-owned Log Analytics workspace, explicit retention)

SecuritySerilog file: local development only
```

Out of scope, as separate requirements: a WORM export of the table, and security-detection alert rules (failed-login bursts, 403 spikes, silence of the audit log).

## 3. Azure resources (`infra/security-audit/main.bicep`)

All of these live in a resource group owned by the security team, **outside** the reach of the app's CI/CD service principal. The Bicep is not part of the app pipelines.

| Resource | Notes |
|---|---|
| Log Analytics workspace | Dedicated to security audit. CanNotDelete lock. Nobody holds the Data Purger role in normal operation. |
| Custom table `SecurityAudit_CL` | Analytics plan, `retentionInDays` and `totalRetentionInDays` from parameters. Schema in section 4. |
| Data collection rule (DCR) | `kind: Direct`, so it has its own logs ingestion endpoint and no DCE is needed. Input stream `Custom-SecurityAudit`, output to `SecurityAudit_CL`. |
| Role assignments | Each app managed identity → **Monitoring Metrics Publisher**, scoped to **the DCR only**. No roles on the workspace, so no read or purge. |
| Reader access | Security reader group → Log Analytics Reader scoped to the `SecurityAudit_CL` table. |

Deploy (per environment, by the security team):

```sh
az deployment group create \
  --resource-group <security-audit-resource-group> \
  --parameters infra/security-audit/main.nonprod.bicepparam
```

Its outputs `ingestionEndpoint` and `dcrImmutableId` become the Web Deploy parameters **Security Audit Ingestion Endpoint** and **Security Audit DCR Immutable Id** of the Api and the Scheduler (`Deployment/publish-web-profile-*.proj`). While they are empty, a deployed app stores **no** security events, so deploy these resources before or together with the app.

## 4. Event schema (`SecurityAudit_CL`)

| Column | Type | Notes |
|---|---|---|
| TimeGenerated | datetime | UTC timestamp of the log event |
| EventId | string | GUID |
| EventType | string | `Authentication`, `Authorization`, `DataChange` or `Security`, from the writing class |
| Action | string | The `EventName` property when present (domain events), otherwise the writing class |
| Outcome | string | `Failure` for warning and above, otherwise `Success` |
| ActorId | string | Entra object id of the user |
| ActorType | string | `User` / `Service` / `Anonymous` |
| TargetType | string | Not filled by the blueprint |
| TargetId | string | Not filled by the blueprint |
| SourceIp | string | |
| UserAgent | string | |
| CorrelationId | string | Trace id |
| AppInstance | string | `WEBSITE_INSTANCE_ID` / machine name |
| Details | dynamic | Rendered message, level, source class, the message template's properties, exception type and message (no stack trace) |

## 5. Application (`Infrastructure/Api/Logging/SecurityAudit/`)

`AppAddSecurityAudit` (called by the Api and the Scheduler) registers the sink only when the `SecurityAudit` section holds an ingestion endpoint and DCR immutable id.

- **Request details** (`SecurityAuditEnricher`): the event id, actor, client and trace id are added while the request is still running, because the upload happens later on a background thread. The actor type is `Service` when there is no HTTP context.
- **Mapping** (`AuditEventMapper`): as in section 4.
- **Buffering, batching and retries**: Serilog's own batching (`SecurityAuditLoggerSettings`), with up to `QueueCapacity` (10,000) queued events and batches of up to 500. Logging never blocks or throws into the caller. A failed batch is retried with increasing waits for `RetryTimeLimit` (one hour), then dropped.
- **Rejected batches** (`SecurityAuditSink`): a batch that Azure Monitor rejects (4xx other than 401, 403, 408 and 429, or a serialization error) is dropped instead of retried, so it cannot block the batches behind it. 401 and 403 are retried because a new role assignment takes minutes to apply.
- **Shutdown**: disposing the logger uploads the queued events. When an upload fails during shutdown, the remaining events are lost. One upload attempt takes at most 10 seconds.
- **Telemetry**: meter `Enigmatry.Entry.Blueprint.SecurityAudit` with counters `audit.received`, `audit.sent`, `audit.failed` and `audit.dropped`, through the normal OpenTelemetry pipeline (ServiceDefaults subscribes to `Enigmatry.Entry.Blueprint.*`).
- **Health check** (Api, `security-audit`): Degraded while the last upload failed.
- **Local file**: the `SecuritySerilog` file sink is configured in `appsettings.Development.json` only. Deployed apps write no security events to disk, so there is no second copy of them that the app identity can read or change.

## 6. Failure semantics

| Situation | Behaviour |
|---|---|
| Upload fails transiently | Retry for up to one hour, then drop and count in `audit.dropped`; `audit.failed` increments; the health check reports Degraded. |
| Azure Monitor rejects a batch | The batch is dropped; `audit.failed` and `audit.dropped` increment; an error is logged. |
| Queue full | New events are lost. Serilog does not report this, so `audit.dropped` does not count them; they show as `audit.received` staying ahead of `audit.sent`. |
| Upload fails during shutdown | Queued events are lost; an error is logged. |
| No ingestion configuration outside Development | Security events are not stored, and nothing reports it. |
| Process crash | Buffered events are lost (accepted). |

Known gap: when the SDK splits a large batch into several requests and only some fail transiently, the retry re-sends the whole batch, so some rows can be stored twice (same `EventId`).

## 7. Tests and evidence (needed to close the finding)

In the repo (`Api.Tests/CoreFeatures/`):

- The local security log file rolls daily (`SecurityLoggerFixture`).
- A logged event is uploaded when the logger is disposed, with the user and IP address of the request it was logged in.
- A transient failure is left to Serilog to retry, a retried event keeps its `EventId`, and a rejected batch is dropped and counted.
- Template events map to the schema; `Details` carries the exception type and message but no stack trace.

Manual, in a non-production environment:

- Deploy the Bicep, set the two Web Deploy parameters, trigger a 401/403: rows arrive in `SecurityAudit_CL`.
- The app identity gets **403** when it tries to query or purge the table.

## 8. Open decisions

- [ ] Retention period (interactive, total): parameters, defaults 90 / 730 days for production. Check legal and compliance requirements per project.
- [ ] Which team owns the workspace and subscription, and who is in the reader group: per project.
- [ ] WORM export and security-detection alert rules: separate requirements.
