# IT Helpdesk Support System – Technical Specification

Version: 0.1 (2025‑09‑27)

This document translates the Requirements Specification (docs/requirements.md) into an implementable architecture and delivery plan grounded in current Microsoft platform guidance. It covers architecture, data model, security, observability, testing, deployment, and an initial sprint plan.

### Infra status (Sep 27, 2025)
- Solution skeleton created: `ai-helpdesk.sln`
- Projects: `Helpdesk.Server` (Blazor Web App), `Helpdesk.Shared` (class library), `Helpdesk.Tests` (xUnit)
- SDK pinned via `global.json` to 9.0.305 for local build consistency. Target upgrade path to .NET 10 remains per requirements and will be executed when CI/hosting images are available.
- Minimal smoke test added using FluentAssertions.
- Initial Ticketing minimal APIs implemented (Issue #4):
  - POST `/api/public/tickets`
  - GET `/api/tickets`
  - GET `/api/tickets/{id}`
  - POST `/api/tickets/{id}/messages`
  All endpoints require an explicit `customerAccountId` on reads/writes to enforce account scoping, except the anonymous public ticket creation which resolves `customerAccountId` from the provided email domain (auto-creating an account when no domain match exists).
- Documentation updated with local development runbook (`docs/development.md`).

- Knowledge Base minimal APIs implemented (Issue #6):
  - GET `/api/kb/articles` – list/search; when `customerAccountId` is provided, returns global + account‑specific articles; otherwise global only.
  - GET `/api/kb/articles/{id}` – fetch single article; enforces account scope.
  - POST `/api/kb/articles` – create article (global or account‑specific).
  - PUT `/api/kb/articles/{id}` – update article; trims title; normalizes tags to comma‑separated.
  - DELETE `/api/kb/articles/{id}` – delete article; enforces account scope.

> Scope Update (2025‑09‑27)
>
> The platform is deployed per MSP (single instance per MSP). It is not multi‑tenant. An instance serves a single MSP that supports multiple customer organizations (“Customer Accounts”). Customer users authenticate and are restricted to their own Customer Account’s data. MSP staff authenticate as Agents/Admins and can work across all Customer Accounts in their instance.

## 1. Architecture Overview

- Target Frameworks
  - Primary: .NET 10 (upgrade path assumed). If SDK availability blocks local builds, use .NET 9 temporarily and bump once .NET 10 GA.
- Solution Layout
  - `src/Server/` ASP.NET Core Web App (Blazor Server + JSON APIs)
  - `src/Shared/` Shared models/DTOs/validation
  - `src/Client/` Reserved for future Blazor WASM or other client
  - `tests/` Unit and integration tests (xUnit)
- Hosting
  - Azure App Service (Linux). Configuration via environment variables (App Service “Application settings” override appsettings using `__`).
- Persistence
  - SQLite via EF Core (current focus). Schema is managed via EF Core migrations, which are applied automatically at startup (`Database.Migrate()`).
- UI
  - Blazor Server components styled with Tailwind CSS. The project no longer ships Bootstrap assets; the main layout and navigation are implemented using Tailwind utility classes.
  - Navigation updates: Public links are labeled “New Ticket” and “Knowledge Base” (no "Public:" prefix). Icons are shown for each item, and on large screens the sidebar can be collapsed to an icon‑only rail with hover tooltips. On small screens, a header hamburger opens a slide‑out navigation drawer.
  - Theme: Primary accents use a rich purple palette. This is implemented by overriding Tailwind `indigo` and `sky` color scales in `tailwind.config.cjs` so existing utility classes (e.g., `bg-indigo-600`, `text-sky-700`, `ring-sky-500`) render as purple without changing component markup. A unit test verifies the compiled CSS contains the expected purple values.
- Realtime
  - ASP.NET Core SignalR for agent notifications; Azure SignalR Service optional for scale‑out.
- Observability
  - Structured logging (ILogger), health checks, and Azure Monitor OpenTelemetry (traces, metrics, logs).
  - Logging is configured via `Logging` in `appsettings*.json` and can enable scopes. Example:
    - `Logging:LogLevel:Default`, `Logging:LogLevel:Microsoft*` to filter noise
    - `Logging:Console:FormatterOptions:IncludeScopes` to include scopes
    - The app enriches logs with Activity correlation (TraceId, SpanId) for diagnostics

## 2. Customer Accounts (Single‑MSP Model)

The instance serves a single MSP that has multiple customer organizations (“Customer Accounts”).

### 2.1 Access Model

- Customer users authenticate and belong to exactly one Customer Account by default.
- MSP staff (Agents/Admins) are not bound to a specific Customer Account and can access all accounts in the instance according to role.

### 2.2 Data Scoping

- Entities that represent customer‑owned data (Ticket, TicketMessage, Attachment, EnvironmentItem, KnowledgeArticle when applicable) include `CustomerAccountId`.
- Authorization rules:
  - Customers: access permitted only when `entity.CustomerAccountId == user.CustomerAccountId`.
  - Agents/Admins: full access across all Customer Accounts (with additional business rules as needed).

### 2.3 EF Core

- No global “tenant” resolver is required. Optionally, implement simple helper methods or repository filters to enforce account scope for customer users at service boundaries.
- Indexes should include `CustomerAccountId` where appropriate for performance (e.g., `(CustomerAccountId, Number)` on Ticket).

## 3. Domain Model (Initial)

- CustomerAccount(Id, Name, ExternalRef?, Status, CreatedAt)
  - Index: Name (non-unique) for quick lookups
  - DAO: `ICustomerAccountDao` registered in DI for CRUD/search helpers
- User (IdentityUser extension) with roles; Customer users linked to one `CustomerAccountId` (or mapping table if multi‑account is later required)
- Ticket(Id, CustomerAccountId, Number, Title, Description, Status, Priority, CategoryId, CreatedByUserId, AssignedToUserId?, CreatedAt, UpdatedAt)
- TicketMessage(Id, TicketId, CustomerAccountId, AuthorUserId?, AuthorType [Customer|Agent|AI], Body, Visibility [Public|Private], CreatedAt)
- Attachment(Id, CustomerAccountId, TicketId, FileName, ContentType, BlobUri, Size, UploadedByUserId, CreatedAt)
- KnowledgeArticle(Id, CustomerAccountId?, Title, Content, Tags, Published, CreatedAt, UpdatedAt)
- EnvironmentItem(Id, CustomerAccountId, Name, Kind, Properties(jsonb), CreatedAt)
- Tag(Id, CustomerAccountId, Name); TicketTag(CustomerAccountId, TicketId, TagId)
- AuditLog(Id, ActorUserId?, Action, EntityType, EntityId, Data(jsonb), CreatedAt)
- Notification(Id, RecipientUserId, Kind, Payload(jsonb), Unread, CreatedAt)

Concurrency: optimistic concurrency is not enabled currently. When an external RDBMS is adopted later, we can enable provider-appropriate concurrency tokens.

Foreign keys (enforced via EF Core migrations):
- Ticket.CustomerAccountId → CustomerAccounts(Id) [Restrict]
- Ticket.CreatedByUserId → AspNetUsers(Id) [Restrict, optional]
- Ticket.AssignedToUserId → AspNetUsers(Id) [Restrict, optional]
- TicketMessage.TicketId → Tickets(Id) [Cascade]
- TicketMessage.CustomerAccountId → CustomerAccounts(Id) [Restrict]
- TicketMessage.AuthorUserId → AspNetUsers(Id) [Restrict, optional]

## 4. Authentication & Authorization

- Phase 1: ASP.NET Core Identity (EF Core store). Roles: Customer, Agent, Admin, AI Agent (virtual actor). Anonymous may be used only for ticket creation if enabled.
- Authorization:
  - Role‑based and policy‑based (e.g., `RequireRole("Agent","Admin")`). For Customer role, require account‑scoped checks (`CustomerAccountId`) at service boundary.
  - Blazor components use `[Authorize]` directive and `<AuthorizeView/>` for conditional UI.
- Phase 2: Microsoft Entra ID integration; map Entra groups/app roles to policies.

### 4.1 Role Names and Claim Types (Code Anchors)

To prevent string drift, the application defines canonical role and claim names in `Helpdesk.Shared`:

- Roles: `Helpdesk.Shared.Auth.AppRoles` – `Customer`, `Agent`, `Admin`, `AI` (+ helper `AgentOrAdmin`).
- Claims: `Helpdesk.Shared.Auth.AppClaimTypes.CustomerAccountId` – GUID linking a user to a Customer Account.

On the server, reusable authorization policies are registered via `Helpdesk.Server.Auth.AuthorizationPolicies.AddAppAuthorization(...)`. The initial policy `AgentOrAdmin` maps to `RequireRole(AppRoles.AgentOrAdmin)` and can be used by endpoints and Blazor components. Identity/user store wiring is tracked in follow‑up issues under this epic.

## 5. API Surface & Error Handling

### 5.1 Sample Endpoints

- Public
  - `POST /api/public/tickets` – anonymous submit (captcha/rate limit); response includes ticket reference token
- Agent/Admin
  - `GET /api/tickets?status=&assignee=&page=` – paginated, tenant‑scoped
  - `GET /api/tickets/{id}` – detail
  - `POST /api/tickets/{id}/messages` – add reply (public/internal)
  - `POST /api/tickets/{id}/attachments` – multipart upload → blob storage
  - `GET /api/kb/articles?query=` – search

### 5.2 Validation & Errors

- Use `[ApiController]` for automatic 400 responses on model validation failures.
- Standardize non‑2xx responses with RFC7807 `ProblemDetails`. Add `traceId` and machine/node info using `ProblemDetailsOptions.CustomizeProblemDetails`.

## 6. Blazor Server UI

- Customer: create ticket (anonymous), view ticket via secure link/token, add replies/attachments.
- Agent: queues (My, Unassigned, High Priority), filters/sorts, ticket detail timeline, internal notes, KB suggestions, quick actions.
- Admin: tenants, users/roles, KB management, environment catalogue, settings.
- SignalR pushes: new assignments, message updates, SLA alerts, AI agent handoffs.

- Render mode: Pages that handle client events (e.g., button clicks) must declare `@rendermode InteractiveServer` to enable interactivity. Static pages may omit it. The Public “New Ticket” page (`src/Server/Components/Pages/Public/NewTicket.razor`) is interactive so the Submit action works.

## 7. File Attachments

- Client: `<InputFile>` with explicit count/size/type limits and safe previews.
- Server: stream uploads directly to Azure Blob Storage; store metadata + blob URI in DB.
- Limits: set Kestrel `MaxRequestBodySize` and `FormOptions.MultipartBodyLengthLimit`. For Blazor Server, consider SignalR `HubOptions.MaximumReceiveMessageSize` for large file lists. Avoid buffering large files in memory; prefer streaming.

## 8. Data Access & EF Core

- Provider: `Microsoft.EntityFrameworkCore.Sqlite` (current sprint default). Optional: `Npgsql.EntityFrameworkCore.PostgreSQL` when a PostgreSQL connection string is provided via `ConnectionStrings__Default`.
- Schema: managed with EF Core migrations. The application runs `Database.Migrate()` on startup to create/update the schema. The initial migration includes Identity (with `ApplicationUser.CustomerAccountId`) and domain tables.
- Performance: async queries; filtered includes; compiled queries for hot paths; careful usage of `AsNoTracking` for read‑only views.
- Context lifetime: factory (`AddDbContextFactory`) to align with per‑request tenant context.

## 9. Background Processing

Use `BackgroundService`/`IHostedService` for:

- Notification dispatcher (email/web) with retries
- SLA checks/escalations
- Optional: search index refresh, data sync

Ensure graceful shutdown and DI scope creation inside the worker loop.

## 10. Notifications & Email

- In‑app notifications via SignalR and DB persistence.
- Email options (choose one to start):
  - Azure Communication Services Email SDK (`EmailClient`) for API‑based send, or
  - SMTP using MailKit with XOAUTH2 when needed.
- Templates: store template metadata and render bodies server‑side; respect tenant branding.

Implementation (initial):
- Added an `EmailOutbox` table to persist pending emails with `State`, `Attempts`, `NextAttemptAt`, and `LastError` fields.
- Background worker `EmailDispatcher` polls the outbox and sends messages via the configured `IEmailSender` with exponential backoff on failure.
- `IEmailSender` implementations:
  - `AcsEmailSender` (Azure Communication Services Email SDK) – preferred when ACS is configured.
  - `SmtpEmailSender` (MailKit) – used when SMTP is configured.
  - `NoopEmailSender` – default when neither ACS nor SMTP is configured; logs instead of sending.

Configuration (environment variables):
- ACS (preferred):
  - `Email__ACS__ConnectionString` – ACS Email connection string.
  - or `Email__ACS__Endpoint` + `Email__ACS__UseManagedIdentity=true` – use Managed Identity.
  - `Email__ACS__From` and `Email__ACS__FromName` – default sender.
- `Email__Smtp__Host` – SMTP host (when set, SMTP sender is enabled)
- `Email__Smtp__Port` – SMTP port (default `587`)
- `Email__Smtp__UseSsl` – `true` for implicit SSL (465), otherwise STARTTLS when available
- `Email__Smtp__Username` – username (optional)
- `Email__Smtp__Password` – password (optional)
- `Email__Smtp__From` – default From address
- `Email__Smtp__FromName` – default From display name

Notes:
- In multi‑instance deployments, consider using database‑level locking supported by the chosen provider for the outbox. The initial implementation marks items as `Sending` before dispatch; with a single worker this is sufficient.
- Future: add SignalR hub to push real‑time agent notifications and wire ticket events to enqueue outbound emails (assignment, updates, etc.).

## 11. Security & Data Protection

- Secrets/config via environment variables in App Service; avoid storing secrets in code or appsettings.json.
- Data Protection keys:
  - Default App Service path is not encrypted at rest. For production, persist keys to Azure Blob Storage and protect with Azure Key Vault to avoid cookie breakage during restarts and to secure at rest.
- Logging: structured logs with category/level filters; do not log PII or secrets. Add trace IDs in scope.

- Roles and authentication hardening:
  - Application roles are `Customer`, `Agent`, `Admin`, and `AI`.
  - The `AI` role represents a service account used by automation. Users in the `AI` role cannot authenticate via normal login flows; they are intended to be assignable to tickets and act programmatically only.
  - The `AgentOrAdmin` authorization policy protects agent/admin UI and APIs; `AI` is purposefully excluded from this policy.

- Environment Catalog secrets:
  - Environment item secrets are encrypted at rest using ASP.NET Core Data Protection.
  - API surfaces secret key names only; plaintext values are never returned over the wire.
  - Secrets can be created/updated via `POST /api/env/items/{id}/secrets` and listed (keys only) via `GET /api/env/items/{id}`.

- Application Settings:
  - Configuration items (e.g., OpenAI API key) are stored in the database table `AppSettings`.
  - Values are encrypted at rest using the same Data Protection mechanism as environment secrets.
  - The API never returns plaintext values; list endpoints return metadata only.
  - Manage via Admin UI at `/admin/settings` or API endpoints under `/api/settings`.

Implementation status (Sep 27, 2025):
- Security headers middleware adds CSP, X-Content-Type-Options, X-Frame-Options, Referrer-Policy, and a minimal Permissions-Policy.
  - CSP defaults: `default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; font-src 'self' data:; script-src 'self'; connect-src 'self' wss:; frame-ancestors 'none'`.
  - To comply with `script-src 'self'` (no inline scripts), the inline `<ImportMap />` tag in the root Razor component was removed. This prevents the browser from blocking inline import maps on pages like `/login` under the configured CSP.
- Antiforgery enabled for Razor/Blazor forms via `app.UseAntiforgery()`.
- Audit logger (`IAuditLogger`) records structured audit events to application logs for sensitive actions (KB CRUD, env secret set/delete, public ticket creation), and now also for security and admin operations:
  - Authentication events: login success/failure, logout
  - Admin settings changes: set/delete configuration values (no plaintext values logged)
  - User management: user invite creation and role updates
  - Customer administration: create/update/delete accounts and domain add/remove

## 12. Health, Readiness, Diagnostics

- Health endpoints:
  - `/healthz/live` – liveness (no external deps)
  - `/healthz/ready` – readiness (DB, Blob, optional SignalR Service)
- App Service Health Check: configure to `/healthz/ready` to remove unhealthy instances from LB.
- Telemetry: add `Azure.Monitor.OpenTelemetry.AspNetCore` package and configure connection string via env var to collect traces/metrics/logs automatically.

## 13. Testing Strategy

- Scope and goals
  - Provide fast, reliable feedback on core behaviors (tickets, KB, attachments, security, health) with minimal flakiness.
  - Enforce account‑level data scoping, authorization, and security headers via repeatable tests.
  - Produce code coverage to guide additions and prevent regressions. Coverage gates will be introduced in CI once stabilized.

- Testing layers
  - Unit tests: xUnit + FluentAssertions. Focus on pure logic (helpers, policies, formatters) and service classes (e.g., `EmailDispatcher`, secret protection) using fakes.
  - Integration tests: `WebApplicationFactory<Program>` with ephemeral SQLite database. Seed minimal data per test; assert end‑to‑end behavior over HTTP for minimal APIs (Tickets, KB, Attachments, Health). Avoid network/external dependencies unless explicitly configured.
  - E2E tests (future): Playwright for critical UI flows (Ticket CRUD, attach file, link to KB). Tracked separately and enabled once UI stabilizes.

- Conventions
  - Project: `tests/Helpdesk.Tests` targeting `net9.0` alongside server/shared projects.
  - Naming: `<Area>/<Subject>Tests.cs` with method names describing behavior, e.g., `Public_Create_Then_Get_List_Detail`.
  - Arrange/Act/Assert with clear scopes; avoid hidden shared state. Prefer factory/builders for seed data where helpful.
  - Determinism: each integration test creates its own SQLite file path and calls `Database.Migrate()`; no global DB re‑use.

- Test utilities and patterns
  - Custom `WebApplicationFactory<Program>` sets `ConnectionStrings:Default` to a unique SQLite file and ensures schema creation at startup.
  - For email dispatching, tests inject a fake `IEmailSender` and assert outbox transitions, retry/backoff, and error capture.
  - Security: verify CSP and other headers on `GET /` and validate rate limiting and antiforgery where applicable.
  - Health: assert `/healthz/live` and `/healthz/ready` return 200 when dependencies are healthy.

- Coverage
  - Local: `dotnet test --collect:"XPlat Code Coverage"` to emit Cobertura at `tests/Helpdesk.Tests/TestResults/<run>/coverage.cobertura.xml`.
  - CI: a GitHub Actions job (tracked by issue #29) will publish coverage artifacts and, once stable, enforce a per‑PR minimum for changed lines.
  - Targets: prioritize coverage on touched areas. As the codebase grows, raise the floor; initial qualitative goal is to cover critical services, policies, and all public minimal APIs.

- How to run
  - Build: `dotnet build ai-helpdesk.sln` (must pass with 0 warnings).
  - Unit/Integration: `dotnet test ai-helpdesk.sln`.
  - With coverage: `dotnet test --collect:"XPlat Code Coverage"`.

See also: `docs/testing.md` for step‑by‑step commands, developer tips, and troubleshooting.

## 14. Deployment & Configuration

### 14.1 App Service (Linux)

- Supported environment variables (examples). Use `__` (double underscore) to denote sections:

```
ASPNETCORE_ENVIRONMENT=Production
ConnectionStrings__Default=DataSource=helpdesk.db
Storage__Blob__ConnectionString=...
Storage__Blob__ContainerName=attachments
Storage__Local__Root=./blobstore
DataProtection__Directory=/home/data-protection-keys
APPLICATIONINSIGHTS_CONNECTION_STRING=InstrumentationKey=...;IngestionEndpoint=...
RateLimiting__PublicTickets__PermitLimit=5
RateLimiting__PublicTickets__WindowSeconds=60
```

- If containerized: set `WEBSITES_PORT` and expose the same port in the container. Configure health check path.

- Default Admin seeding: set `Identity__DefaultAdmin__Email` and `Identity__DefaultAdmin__Password` as App Settings to bootstrap the first admin on a fresh deployment. See Deployment Guide → "Default Admin User (Azure/Production)" in `docs/deployment.md` for portal steps and an Azure CLI example. Remove the password setting after first sign-in.

### 14.2 CI/CD (outline)

- Build → Unit tests → Integration tests (ephemeral DB) → Publish → Deploy to App Service → Smoke `/healthz/ready`.

## 15. Security Controls (Initial)

- Role/policy guards on all endpoints and UI routes
- Tenant verification on every query/command (filters + explicit service checks)
- Input validation; standardized ProblemDetails error payloads
- Rate limiting on anonymous ticket creation — implemented via `AddRateLimiter` token bucket policy (`public-ticket`). Defaults: 5 requests per 60s per IP. Tunable via env vars.
- CSP and antiforgery for form posts — CSP middleware in pipeline, antiforgery enabled for Razor/Blazor forms- Antiforgery middleware is enabled via `app.UseAntiforgery()` and configured with `services.AddAntiforgery` using the `RequestVerificationToken` header.
- Server-side `HttpClient` (used by Blazor Server components) automatically attaches the antiforgery request token for unsafe HTTP methods (including API calls) via a DI-registered `AntiforgeryHandler` delegating handler.
  - When `HttpContext` is present, tokens are retrieved via `IAntiforgery.GetAndStoreTokens` and both the header and antiforgery cookie are attached to the outbound request.
  - When `HttpContext` is not available (common in Blazor Server circuit contexts), the handler now falls back to fetching a token from `GET /antiforgery/token` using an internal named client (`antiforgery-fetch`) and attaches the verification header and antiforgery cookie to the original request.
  - A helper endpoint `GET /antiforgery/token` returns `{ token }` and sets the antiforgery cookie; this is useful for integration tests or non-Blazor clients that need to call state-changing APIs.
  - UI patterns: avoid plain HTML form submissions that could trigger antiforgery validation before Blazor interactivity is established. Prefer explicit `@onclick` handlers on buttons (e.g., `type="button"`) to execute client logic.
 - Server HttpClient base address resolution:
   - The named client `"server"` sets `HttpClient.BaseAddress` using the following order to be safe across contexts:
     1) Current `HttpContext` request scheme/host/port when available (API/integration tests)
     2) Blazor `NavigationManager.BaseUri` when running inside a circuit (no `HttpContext`)
     3) Fallback `http://localhost:5173/` for background tasks
   - Resolving `NavigationManager` from the root provider throws (`InvalidOperationException: Cannot resolve scoped service ...`). The configuration defensively guards against this by preferring `HttpContext` and catching invalid scope resolution when probing for `NavigationManager`.
- Audit logging for admin/security‑sensitive actions — implemented with `IAuditLogger` to emit structured `AUDIT` events.

## 16. Dependencies (Initial Set)

- Server
  - `Microsoft.AspNetCore.Identity.EntityFrameworkCore`
  - `Microsoft.EntityFrameworkCore.Sqlite`
  - `Npgsql.EntityFrameworkCore.PostgreSQL`
  - `Azure.Storage.Blobs`
  - `Azure.Monitor.OpenTelemetry.AspNetCore`
  - `Microsoft.AspNetCore.Diagnostics.HealthChecks`
  - `Azure.Monitor.OpenTelemetry.AspNetCore`
  - `Microsoft.AspNetCore.DataProtection` (built-in)

## 17. Environment Catalog (Initial)

- Entities
  - `EnvironmentItem` (Id, CustomerAccountId, Name, Kind, Properties(jsonb), CreatedAt)
  - `EnvironmentSecret` (Id, CustomerAccountId, EnvironmentItemId, Key, EncryptedValue, CreatedAt)
  - `TicketEnvironmentItem` (CustomerAccountId, TicketId, EnvironmentItemId)

- API
  - `POST /api/env/items` – create item with optional `secrets` map; secrets are encrypted.
  - `GET /api/env/items?customerAccountId=...` – list items for an account.
  - `GET /api/env/items/{id}?customerAccountId=...` – item detail; includes `secretKeys` only.
  - `PUT /api/env/items/{id}?customerAccountId=...` – update name/kind/properties.
  - `POST /api/env/items/{id}/secrets?customerAccountId=...` – create/update a secret by key (no plaintext ever returned).
  - `DELETE /api/env/items/{id}/secrets/{key}?customerAccountId=...` – delete a secret key.
  - `DELETE /api/env/items/{id}?customerAccountId=...` – delete an item; secrets and ticket links cascade.
  - `POST /api/tickets/{id}/env-items` – link an environment item to a ticket.
  - `GET /api/tickets/{id}/env-items?customerAccountId=...` – list linked items on a ticket.

All API operations enforce `CustomerAccountId` scoping.
- Tests
  - `Microsoft.AspNetCore.Mvc.Testing`
  - `xunit`, `FluentAssertions`

## 17. Key Implementation Sketches

### 17.1 Account‑Scoped Access Helper

```csharp
public static class AuthorizationGuards
{
    public static void MustOwnAccount(HttpContext http, Guid customerAccountId)
    {
        if (http.User.IsInRole("Agent") || http.User.IsInRole("Admin")) return;
        var userAccountId = http.User.FindFirst("customer_account_id")?.Value;
        if (!Guid.TryParse(userAccountId, out var uid) || uid != customerAccountId)
            throw new UnauthorizedAccessException("Access denied for this account");
    }
}
```

### 17.3 ProblemDetails Customization

```csharp
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = ctx =>
    {
        ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier;
        ctx.ProblemDetails.Extensions["nodeId"] = Environment.MachineName;
    };
});
```

### 7. Attachments & Blob Storage

- Storage provider abstraction `IAttachmentStorage` with two implementations:
  - `AzureBlobAttachmentStorage` (default when `Storage:Blob:ConnectionString` is present)
  - `LocalFileAttachmentStorage` (fallback for dev/test; stores under `./blobstore`)
- API endpoints
  - `POST /api/tickets/{id}/attachments` – multipart/form-data, fields: `customerAccountId` (Guid), `file` (IFormFile). Max 10 MB. Returns `AttachmentDto`.
  - `GET /api/tickets/{id}/attachments?customerAccountId=...` – list attachments for a ticket.
- Metadata persisted in `Attachment` table: filename, content type, size, blob URI.
 - Validation
   - Size limit enforced by `Attachments:MaxFileSizeBytes` (default 10 MB)
   - MIME types and file extensions enforced by `Attachments:AllowedContentTypes` and `Attachments:AllowedExtensions`
- Config
- `Storage:Blob:ConnectionString` – Azure Blob connection string
- or `Storage:Blob:ServiceUri` + `Storage:Blob:SasToken` – service SAS authentication
- or `Storage:Blob:ServiceUri` + `Storage:Blob:UseManagedIdentity=true` – Managed Identity authentication
- `Storage:Blob:ContainerName` – default `attachments`
- `Storage:Blob:CreateContainer` – default `true` (set `false` to avoid provisioning on startup)
  - `Storage:Local:Root` – local root folder for fallback storage (default `./blobstore`).

## 18. Non‑Functional Targets

- Performance: pagination everywhere; indexes; async; compiled queries; minimal allocations in hot paths.
- Scalability: horizontal scaling on App Service; Azure SignalR to offload connections when necessary.
- Availability: health checks, App Service Health Check; Data Protection keys persisted externally to survive restarts and scale events.
- Security: HTTPS enforced; secrets management; log redaction; least privilege for managed identities.

## 19. Delivery Plan (Initial Sprints)

### Sprint 1 (Infra + Core CRUD)
- Solution scaffolding and baseline packages
- Identity (local) and roles; minimal auth flows
- CustomerAccount model; user linkage to accounts
- EF Core setup, initial migration, Ticket + Message aggregates
- Health endpoints, logging, OpenTelemetry wiring
- Unit tests for account scoping and repositories

### Sprint 2 (Agent UI + Storage)
- Blazor Server agent views (queue list, ticket detail)
- File uploads to Azure Blob; attachment listing
- Notifications: SignalR basic push on ticket updates
- ProblemDetails standardization across APIs
- Integration tests with `WebApplicationFactory`

### Sprint 3 (Admin + KB + Hardening)
- Admin pages (tenants/users/kb articles)
- Knowledge base CRUD/search (basic)
- Audit logging and initial reports
- Rate limiting for public ticket endpoint
- CI/CD pipeline with smoke checks; Data Protection keys to Blob + Key Vault

## 20. References (Microsoft Learn)

- Authorization & policies in ASP.NET Core: https://learn.microsoft.com/aspnet/core/security/authorization/policies
- Role‑based authorization: https://learn.microsoft.com/aspnet/core/security/authorization/roles
- Blazor authentication & AuthorizeView: https://learn.microsoft.com/aspnet/core/blazor/security/
- EF Core global query filters & multi‑tenancy: https://learn.microsoft.com/ef/core/querying/filters and https://learn.microsoft.com/ef/core/miscellaneous/multitenancy
- EF Core migrations: https://learn.microsoft.com/ef/core/managing-schemas/migrations/
- ProblemDetails & API behavior: https://learn.microsoft.com/aspnet/core/web-api/
- Blazor file uploads: https://learn.microsoft.com/aspnet/core/blazor/file-uploads
- Azure Blob Storage (.NET): https://learn.microsoft.com/azure/storage/blobs/storage-quickstart-blobs-dotnet
- App Service configuration & env vars: https://learn.microsoft.com/azure/app-service/configure-common and https://learn.microsoft.com/aspnet/core/host-and-deploy/azure-apps/
- Data Protection keys on App Service & external storage: https://learn.microsoft.com/aspnet/core/security/data-protection/configuration/default-settings and https://learn.microsoft.com/aspnet/core/security/data-protection/implementation/key-storage-providers
- Health checks: https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks and App Service Health Check: https://learn.microsoft.com/azure/app-service/monitor-instances-health-check
- Logging in ASP.NET Core: https://learn.microsoft.com/aspnet/core/fundamentals/logging
- Azure Monitor OpenTelemetry for ASP.NET Core: https://learn.microsoft.com/azure/azure-monitor/app/opentelemetry-dotnet-migrate
- SignalR scaling & Azure SignalR Service: https://learn.microsoft.com/aspnet/core/signalr/scale
- Integration testing with WebApplicationFactory: https://learn.microsoft.com/aspnet/core/test/integration-tests
- Agent UI (Issue #8):
  - New Blazor pages under `src/Server/Components/Pages/Agent/`:
    - `Queue.razor` – lists tickets for a specified `customerAccountId` with optional status filter; links to ticket details.
    - `Ticket.razor` – shows ticket detail, message thread, quick add message, and lists attachments.
    - `Notifications.razor` – simple notification center allowing list and mark‑read for a specified `userId`.
  - Navigation updated to include “Agent Queue” and “Notifications”.
  - Minimal Notifications APIs added:
    - GET `/api/notifications?userId=...&unreadOnly=...`
    - POST `/api/notifications/{id}/read?userId=...`
  - Tests added in `tests/Helpdesk.Tests/Api/NotificationsApiTests.cs`.
