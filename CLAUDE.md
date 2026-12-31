# Entry Blueprint

## Project Overview

Entry Blueprint is a .NET 11 + Angular 21 application built on Enigmatry Entry's `blueprint` template. It uses Vertical Slice Architecture, CQRS via MediatR, DDD-style domain entities, EF Core with SQL Server, Autofac DI, background scheduling, and Angular code generation from C# configuration. The Users and Products features are reference implementations to copy when adding new features.

Coding standards, testing, code review and the Jira/Azure DevOps workflows come from the `entry-blueprint` Claude Code plugin (enabled in `.claude/settings.json`). This file holds what is specific to this repository. The plugin's branch and pull-request skills read the project's Jira and Azure DevOps identifiers from a `## Known identifiers` section (Jira project key, Atlassian cloud ID, Azure DevOps org/repo/project, default branch).

## Architecture

**Backend projects:**
| Project | Role |
|---------|------|
| `Api` | ASP.NET Core – controllers + query handlers, organized by feature |
| `Domain` | Domain entities, commands, FluentValidation validators, domain events |
| `Core` | Base entity types and shared interfaces |
| `Infrastructure` | EF Core `AppDbContext`, Autofac DI modules, EF configurations, identity |
| `ApplicationServices` | Application-level cross-cutting services (e.g. auditing) |
| `Scheduler` | Background jobs via Quartz.NET (`EntryJob<TRequest>` base) |
| `Data.Migrations` | EF Core migrations and `AppDbContext` startup project |
| `CodeGeneration.Setup` | C# configuration that drives Angular component code generation |
| `ServiceDefaults` | Shared .NET Aspire configuration (OpenTelemetry, health checks) |
| `AppHost` | .NET Aspire orchestration host |

**Frontend:** Angular 21 standalone components in `enigmatry-entry-blueprint-app/src/app/`, structured as `core/`, `features/`, `shared/`, `api/`.

**Database:** SQL Server via EF Core 11 (code-first, repository pattern). Tests use Testcontainers for isolated SQL Server containers.

## Key Conventions

- **Feature patterns** (queries, commands, controllers, domain entities, EF configurations, Autofac modules) follow the `entry-blueprint:aspnet-rest-apis` skill; the Products and Users features are the reference implementations.
- **Enums** — `ProductType`, `ProductStatus` and `PermissionId` are plain C# enums. `UserStatus` is the SmartEnum example: an `EntityWithEnumId` entity with the `Ardalis.SmartEnum` id `UserStatusId`, configured with `EntityWithEnumIdConfiguration<TEntity, TId>` (see `UserStatusConfiguration`); EF, JSON and Swagger converters come from `Enigmatry.Entry.SmartEnums.*`. Existing entities keep their identifier types.
- **Security logging** — inject `ISecurityLogger<TEnclosingClass>` (from `Core/Logging/`) for authentication, authorization and audit events; it writes to a standalone Serilog logger, never to the application log. Unless `SecurityAudit:Enabled` is `false` (as in Development and tests), an extra Serilog sink uploads events through the Azure Monitor Logs Ingestion API to the append-only `SecurityAudit_CL` table (buffered, batched, never throws into the caller; failures show in the application log and the `security-audit` health check); the `SecuritySerilog` file sink exists in `appsettings.Development.json` only. A deployed app refuses to start without `SecurityAudit:IngestionEndpoint` and `SecurityAudit:DcrImmutableId`, which the Azure infrastructure templates set as app settings on the web app. Design and trade-offs: `Documentation/security-audit-logging.md`. Use `ILogger<T>` for everything else.
- **Health check token** — `/healthcheck` requires `?token=` matching `HealthChecks:RequiredToken`, which each environment stores in its Key Vault as secret `HealthChecks--RequiredToken`; never put it in a publish profile or `parameters.xml`. Entry's `AddEntryHealthChecks` refuses to start the API when the token is empty.
- **Central Package Management** — all NuGet versions are declared in `Directory.Packages.props` only; never add `Version=` to a `<PackageReference>` in a `.csproj`.
- **npm supply chain** — the `.npmrc` in both npm folders sets `ignore-scripts=true` (no dependency needs its install script; the prebuilt binaries come through optional dependencies) and `min-release-age=1` (days; applies when npm resolves versions, e.g. `npm install <pkg>` or `ng update`, while `npm ci` installs the lock file as is). Use Node 24.19+ (npm 11.17+): older npm ignores `min-release-age`, and `npm audit signatures` with it set needs 11.17. Run one package's script with `npm rebuild <pkg> --ignore-scripts=false`; take an urgent fix younger than a day with `--min-release-age=0`. The CI build verifies registry signatures after `npm ci` (`auditNpmSignatures`).
- **Code quality** — `TreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, and `Nullable` are all enabled.
- **Backend tests** use NUnit 5 (the version in `Directory.Packages.props`), Shouldly, FakeItEasy and Verify. Integration tests inherit from `IntegrationFixtureBase` (WebApplicationFactory + Testcontainers SQL Server), use the `Client.GetAsync<T>()` / `Client.PostAsync<>()` helpers, assert with `Verify()` snapshot files (`.verified.txt`), and are marked `[Category("integration")]`. Test builders in `Domain.Tests/{Feature}/{Entity}Builder.cs` use fluent `With*()` methods and an implicit conversion to the entity.
- **Frontend unit tests** run on Vitest through Angular's `@angular/build:unit-test` builder (the `test` target in `angular.json`: jsdom, Vitest globals, coverage scope in `coverageInclude`/`coverageExclude`). Shared setup is `src/testing/setup.ts` (zone.js Vitest patch, silenced console) and test builders live in `src/testing/builders/`. Mock dependencies through TestBed providers (`useValue`, `TestBed.overrideProvider`); the builder rejects `vi.mock` for relative imports. `npm run test:ci` writes `junit.xml` and `coverage/lcov.info`, the files the CI pipeline templates publish; `vitest.config.js` sets that coverage directory and writes coverage when a test fails too.
- **Angular code generation** — add `IListComponentConfiguration<T>` / `IFormComponentConfiguration<T>` to `CodeGeneration.Setup/Features/{Feature}/`, rebuild that project, then run `npm run codegen:run`; generated files in `src/app/features/` must not be edited manually.
- **Content Security Policy** — the CSP header is set by `CspMiddleware` (Infrastructure/Api/Csp), not by web.config. The SPA policy lives in `SpaContentSecurityPolicyValue` (appsettings, Web Deploy token `__spaContentSecurityPolicyValue__`) and must contain `**PLACEHOLDER_NONCE_SERVER**`; the placeholder is replaced per request in the header and in `wwwroot/index.html` (`ngCspNonce` on `<app-root>`), which is served only by the nonce-injecting SPA fallback. Never add `'unsafe-inline'` back.

## Backend Scripts

```sh
dotnet build
dotnet run --project Enigmatry.Entry.Blueprint.Api
dotnet run --project Enigmatry.Entry.Blueprint.AppHost # runs all services together via .NET Aspire
dotnet test
dotnet test --filter "FullyQualifiedName~UsersControllerFixture.TestGetAll"  # single test
dotnet test --filter "Category=integration"                                   # integration tests only
```

**Database migrations (from `scripts/`):**
```sh
./add-migration.ps1     # prompts for migration name
./update-databases.ps1
# or directly:
dotnet-ef migrations add <Name> --project ../Enigmatry.Entry.Blueprint.Data.Migrations --startup-project ../Enigmatry.Entry.Blueprint.Data.Migrations --context AppDbContext
```

## Frontend Scripts

All commands run from `enigmatry-entry-blueprint-app/`.

```sh
npm install
npm start                                              # dev server at http://localhost:4200
npm run build
npm test                                               # Vitest, no coverage (watch mode in an interactive terminal)
npm run test:ci                                        # single run with coverage and junit.xml (CI)
npm test -- --filter="my test name"                    # tests whose suite or test name matches
npm run lint                                           # ESLint + Stylelint, auto-fixes
npx playwright test                                    # E2E tests (run from enigmatry-entry-blueprint-tests/)
```

**Code generation (build `CodeGeneration.Setup` first):**
```sh
npm run nswag          # regenerate TypeScript API client from Swagger (requires API running)
npm run codegen:run    # regenerate Angular form/list components
```

## CI/CD

Azure DevOps Pipelines (`Pipelines/azure-pipelines.yml`): pushes to `master`, `main` and `release/*` run the pipeline, and pull requests are validated by a PR build. Deploy branches (`master`, `main`, `release/*`) are packaged and deployed to the test environment; other builds only build and test. To deploy a feature branch to test, set `manualPublishOverride: true` on that branch (never on a deploy branch): its PR build, or a manual pipeline run for the branch, then packages and deploys it. Deployment uses publish profiles in `Deployment/`.

CI restores NuGet packages in locked mode (`restoreLockedMode: true` on the pipeline templates), so the committed `packages.lock.json` files decide which package versions are built. A lock file that no longer matches the package references fails the restore with NU1004: run `dotnet restore` and commit the regenerated `packages.lock.json` files together with every package change. A project opts out with `<RestoreLockedMode>false</RestoreLockedMode>` in its `.csproj`; the AppHost does this on non-Windows agents, because the Aspire SDK adds packages for the operating system that restores it.
