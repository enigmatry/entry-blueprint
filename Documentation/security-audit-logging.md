# Design: tamper-resistant security audit logging

Status: accepted, implemented in BP-1695
Addresses: security finding on `ISecurityLogger<T>` / `SecuritySerilog` (OWASP Top 10:2025 A09 – Security Logging and Alerting Failures)

## 1. Problem

The dedicated security audit logger (`ISecurityLogger<T>` → `SecuritySerilog`) had three problems:

1. **Tamperable.** It wrote to a rolling file on the App Service file system. The app identity can rewrite or delete that file, so it is not an audit log (rated High).
2. **No defined retention.** It fell back to the Serilog File default (`retainedFileCountLimit: 31`), so audit files disappeared after 31 days.
3. **Silent failures.** `WriteTo` swallows sink failures, so lost events went unnoticed.

## 2. Decision

`ISecurityLogger<T>` and its callers stay as they are. The security logger gets one more Serilog sink that sends events to a custom table in a **separate Log Analytics workspace**, through the **Azure Monitor Logs Ingestion API** (DCR-based, Entra-authenticated). The app identity can append rows only. It cannot read, change or delete them. Failures of that sink are visible in the application log and the health check.

```
Api / Scheduler (managed identity)
   │  ISecurityLogger<T> → Serilog (built-in batching) → SecurityAuditSink
   │  Logs Ingestion API (Monitoring Metrics Publisher on the DCR only)
   ▼
DCR ──► SecurityAudit_CL  (separate Log Analytics workspace, explicit retention)

SecuritySerilog file: local development only
```

Out of scope, as separate requirements: a WORM export of the table, and security-detection alert rules (failed-login bursts, 403 spikes, silence of the audit log).

## 3. Azure resources

The Azure infrastructure templates create these, not this repository. For Entry Blueprint that is `tenants/enigmatry/projects/enigmatry-entry-blueprint` in the `enigmatry-cicd-azure-infra` repository, with the shared module `modules/OperationalInsights/securityAuditLog.bicep`.

| Resource | Notes |
|---|---|
| Log Analytics workspace | Dedicated to security audit, in the app's resource group and covered by its CanNotDelete lock. Read access is inherited, the same as for the regular workspace. |
| Custom table `SecurityAudit_CL` | Analytics plan with explicit retention. Schema in section 4. |
| Data collection rule (DCR) | `kind: Direct`, so it has its own logs ingestion endpoint and no DCE is needed. Input stream `Custom-SecurityAudit`, output to `SecurityAudit_CL`. |
| Role assignment | App managed identity → **Monitoring Metrics Publisher**, scoped to **the DCR only**. No roles on the workspace, so no read or purge. |
| App settings | `SecurityAudit__IngestionEndpoint` and `SecurityAudit__DcrImmutableId` on the web app, filled from the DCR. The Api and the Scheduler both read them. |

A deployed app refuses to start while these app settings are missing or invalid, so deploy the infrastructure before the app. An environment without this Azure setup must turn the sink off explicitly with `SecurityAudit:Enabled` = `false`, and then stores security events only in the sinks configured in `SecuritySerilog`.

Anyone with Contributor on the resource group can change or delete these resources. The app identity cannot.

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
| Details | dynamic | Message template, level, source class, the message template's properties, exception type and message (no stack trace) |

## 5. Application (`Infrastructure/Api/Logging/SecurityAudit/`)

`AppAddSecurityAudit` (called by the Api and the Scheduler) registers the sink unless `SecurityAudit:Enabled` is `false`, and stops the startup when the ingestion endpoint or the DCR immutable id is missing or invalid.

- **Request details** (`SecurityAuditEnricher`): the event id, actor, client and trace id are added while the request is still running, because the upload happens later on a background thread. For a validated token the actor comes from the token (`SecurityAuditActor`), because `HttpContext.User` is not set yet at that point. The actor type is `Service` when there is no HTTP context.
- **Mapping** (`AuditEventMapper`): as in section 4. The message template is stored without its values, so personal data in a property is stored once.
- **Successful token validation** is deliberately not an audit event in deployed apps: it is logged at Debug level, because it happens on every request. Entra ID keeps the sign-in log.
- **Buffering, batching and retries**: Serilog's own batching (`SecurityAuditLoggerSettings`), with its default queue limit of 100,000 events. Batches hold up to 500 events (Serilog's default is 1,000), because Azure Monitor accepts 1 MB per call and a split batch can cause duplicates. Failed batches are retried with waits of up to a minute. The retry limit is one hour (Serilog's default is 10 minutes), counted from the first failure since the last successful upload. After that, each batch is tried once and dropped, and from the tenth dropped batch in a row Serilog drops the whole queue on every failure. Logging never blocks or throws into the caller.
- **Timeouts** (`TimeoutAsFailurePolicy`): the SDK ignores a timed-out request when it splits a batch into several requests, so a timeout is turned into an error and the batch is retried.
- **Rejected batches** (`SecurityAuditSink`): a batch that Azure Monitor rejects (4xx other than 401, 403, 408 and 429, or a serialization error) is dropped instead of retried, so it cannot block the batches behind it. 401 and 403 are retried because a new role assignment takes minutes to apply.
- **Shutdown**: disposing the logger uploads the queued events. When an upload fails during shutdown, the remaining events are lost; a batch that was waiting for a retry is not tried again. Both are logged as errors. The 10-second network timeout applies to each network operation, not to the whole upload, and getting an access token comes on top, so there is no fixed upper limit for the shutdown time.
- **Health check** (Api, `security-audit`): Degraded while the last upload failed.
- **Local file**: the `SecuritySerilog` file sink is configured in `appsettings.Development.json` only. Deployed apps write no security events to disk, so there is no second copy of them that the app identity can read or change.

## 6. Failure semantics

| Situation | Behaviour |
|---|---|
| Upload fails transiently | Retry for up to one hour, then drop, eventually including the whole queue. Every failure is logged; the health check reports Degraded. |
| Azure Monitor rejects a batch | The batch is dropped; an error with the number of events is logged; the health check reports Degraded. |
| Queue full | New events are lost and Serilog does not report it. Accepted: 100,000 events only pile up while uploads fail, which is already logged and shown by the health check. |
| Upload fails during shutdown, or a batch is waiting for a retry | The events are lost; an error is logged. |
| Ingestion settings missing or invalid | The app does not start, unless `SecurityAudit:Enabled` is `false`. |
| Process crash | Buffered events are lost (accepted). |

Known gap: when the SDK splits a large batch into several requests and only some fail transiently, the retry re-sends the whole batch, so some rows can be stored twice (same `EventId`).

## 7. Tests and evidence (needed to close the finding)

In the repo (`Api.Tests/CoreFeatures/`):

- The local security log file rolls daily (`SecurityLoggerFixture`).
- A logged event is uploaded when the logger is disposed, with the user and IP address of the request it was logged in.
- A transient failure is left to Serilog to retry, a retried event keeps its `EventId`, and a rejected batch is dropped and reported.
- A timed-out request of a split upload fails the upload, and a batch that is waiting for a retry at shutdown is reported.
- Incomplete ingestion settings stop the startup.
- Template events map to the schema; `Details` carries the exception type and message but no stack trace.

Manual, in a non-production environment:

- Deploy the infrastructure, then the app, and trigger a 401/403: rows arrive in `SecurityAudit_CL`.
- The app identity gets **403** when it tries to query or purge the table.

## 8. Open decisions

- [ ] Retention period (interactive / total): 30 / 90 days for test, 90 / 730 days for production, set in the infrastructure templates. Check legal and compliance requirements per project.
- [ ] Personal data: rows hold email addresses, user names, user ids and IP addresses, and the app cannot delete them. For a created or updated user the email address is the only thing that identifies who was changed. Check this together with the retention period, per project.
- [ ] Whether the workspace needs its own resource group, owned by a security team: per project.
- [ ] WORM export and security-detection alert rules: separate requirements.
