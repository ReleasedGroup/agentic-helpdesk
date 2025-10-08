## Development Setup

Status date: September 28, 2025

- .NET SDK: 9.0.305 (pinned in `global.json`). The product plan tracks .NET 10 as the baseline per `docs/requirements.md`; we will upgrade when CI agents and build images are aligned.
- Node/Tailwind: required. Tailwind is configured via PostCSS and integrated into the .NET build (issue #16).

### Build and Test
- First time setup (UI build):
  - `npm ci` (installs Tailwind/PostCSS toolchain)
- Build: `dotnet build ai-helpdesk.sln` (should complete with 0 warnings, 0 errors)
  - The build runs `npm run build:css` and outputs `src/Server/wwwroot/app.css`.
- Tests: `dotnet test ai-helpdesk.sln`

Notes:
- Shared auth anchors: see `Helpdesk.Shared.Auth.AppRoles` and `AppClaimTypes`.
- Server policies: `Helpdesk.Server.Auth.AuthorizationPolicies.AddAppAuthorization()` registers `AgentOrAdmin`.
- Account-scoped guard: `Helpdesk.Server.Auth.AccountScopeGuard.IsOperationAllowed(user, customerAccountId)` ensures users in the `Customer` role can only act within their own `customer_account_id` claim. Agents/Admins/AI are not restricted by this guard.

### Frontend & CSP
- Strict CSP is enforced by middleware. Policies:
  - `script-src 'self'` — inline scripts and `unsafe-eval` are blocked.
  - `style-src 'self' 'unsafe-inline'` — inline styles are allowed to support Blazor runtime behaviors and style updates; do not rely on this for scripts.
  - `connect-src 'self' ws: wss:` — permits Blazor Server circuits in both local dev (`ws:`) and production (`wss:`).
- Do not include legacy template scripts (e.g., `functions.js`, `gethtml.js`) or libraries that rely on `eval`/`new Function`.
- Only reference static scripts from `wwwroot` (e.g., `app.js`) and Blazor `_framework/blazor.web.js`.
- If adding third-party libraries, ensure they are compatible with `script-src 'self'` (no inline/eval) or refactor to CSP-safe usage.

### EF Core migrations
- Tooling:
  - This repo uses a local .NET tools manifest with `dotnet-ef`. Restore tools before using EF:
    - `dotnet tool restore`
- Create a migration (SQLite by default):
  - `dotnet ef migrations add <Name> -p src/Server/Helpdesk.Server.csproj -s src/Server/Helpdesk.Server.csproj`
  - Examples: `InitialIdentityAndDomain`, `AddTicketAggregateForeignKeys`
- Apply migrations locally (optional; the app also runs `Database.Migrate()` on startup):
  - `dotnet ef database update -p src/Server/Helpdesk.Server.csproj -s src/Server/Helpdesk.Server.csproj`
- Provider notes:
  - When `ConnectionStrings__Default` points to PostgreSQL, the design-time factory switches to Npgsql automatically; generate provider-specific migrations in that mode if needed.
  - For CI verification, migrations are listed via `dotnet ef migrations list` to ensure the design-time build succeeds.

### Project Layout
- `src/Server` – Blazor Web App host (`Helpdesk.Server`)
- `src/Shared` – shared contracts (`Helpdesk.Shared`)
- `tests/Helpdesk.Tests` – xUnit test project (+ FluentAssertions)

### Run
`dotnet run --project src/Server/Helpdesk.Server.csproj`

The app includes Tailwind CSS styles compiled to `wwwroot/app.css`. While developing UI, you can run a CSS watcher in a separate terminal:

```
npm run watch:css
```

This watches `src/Server/Styles/app.css` and recompiles on changes.

### Editing & Line Endings
- Style is enforced by `.editorconfig`.
  - C# → 4 spaces; JSON/YAML/XML/Markdown → 2 spaces.
  - Trim trailing whitespace and ensure a final newline (Markdown is exempt from trimming to preserve hard line breaks).
- Line endings are normalized to LF via `.gitattributes`. Configure editors to use LF to avoid diffs.

### Observability (Local)
- Health endpoints:
  - `GET /healthz/live` – liveness probe with no external dependencies
  - `GET /healthz/ready` – readiness probe (validates DB; adds Blob check when `Storage__Blob__ConnectionString` is configured)
- Azure Monitor OpenTelemetry (optional):
  - Enable by setting either `AzureMonitor__ConnectionString` or `APPLICATIONINSIGHTS_CONNECTION_STRING` in the environment.
  - When enabled, traces/metrics/logs are sent using `Azure.Monitor.OpenTelemetry.AspNetCore`.
 - Logging filters & scopes via configuration:
   - Use `src/Server/appsettings.Development.json` `Logging` section to tune verbosity.
   - Example defaults: EF Core SQL set to `Warning`, scopes included for console logs.
- ProblemDetails error payloads include `traceId` and `nodeId` to correlate with logs.

AI feature flags (local):
- Set `AI__Enabled=true` to enable AI features (admin UI and background worker registration). The triage loop still requires `AiTriage__Enabled=true` to process tickets.

### API quickstart (Ticketing)
The following minimal endpoints are available for development testing:

- POST `/api/public/tickets`
  - Body: `{ "email": "you@company.com", "title": "Printer not working", "description": "Jam after warming up" }`
  - Resolution: The server determines `customerAccountId` from the email domain; if no matching account exists, one is created automatically.
  - Response: `{ id, number, customerAccountId, title }`

- GET `/api/tickets?customerAccountId=<GUID>` → list (latest first)

- GET `/api/tickets/{id}?customerAccountId=<GUID>` → detail including messages/tags

- POST `/api/tickets/{id}/messages`
  - Body: `{ "customerAccountId": "<GUID>", "body": "Investigating", "visibility": "Private", "authorType": "Agent" }`

### API quickstart (Attachments)
- POST `/api/tickets/{id}/attachments`
  - Content-Type: `multipart/form-data`
  - Fields: `customerAccountId` (text, Guid), `file` (file input)
  - Example (curl):
    - `curl -F customerAccountId=<GUID> -F file=@README.md http://localhost:5000/api/tickets/<id>/attachments`
  - Response: `AttachmentDto` with metadata and `blobUri`.
- GET `/api/tickets/{id}/attachments?customerAccountId=<GUID>` → list attachments

Notes:
- Database provider:
  - Defaults to SQLite. `ConnectionStrings__Default` can point to a SQLite file, e.g. `DataSource=helpdesk.db`. On startup, EF Core migrations are applied via `Database.Migrate()`.
  - PostgreSQL is supported when `ConnectionStrings__Default` contains a Postgres connection string (e.g. `Host=...;Database=...;Username=...;Password=...`). When detected, the server will use Npgsql via `UseNpgsql`.
  - Design-time factory (migrations) honors the same environment variable.
- Attachments storage uses Azure Blob when `Storage__Blob__ConnectionString` is configured; otherwise it falls back to a local folder `./blobstore` for development.

Attachment validation configuration (can be set via appsettings or environment variables):
- `Attachments__MaxFileSizeBytes` – maximum upload size in bytes (default 10485760)
- `Attachments__AllowedContentTypes__0..N` – list of allowed MIME types (e.g. `text/plain`, `application/pdf`)
- `Attachments__AllowedExtensions__0..N` – list of allowed file extensions (with leading dot, e.g. `.txt`, `.pdf`)

### Baseline NuGet dependencies (Server)
- Identity: `Microsoft.AspNetCore.Identity.EntityFrameworkCore`
- EF Core providers: `Microsoft.EntityFrameworkCore.Sqlite` (default), `Npgsql.EntityFrameworkCore.PostgreSQL` (optional)
- Azure Storage Blobs: `Azure.Storage.Blobs`
- Observability: `Azure.Monitor.OpenTelemetry.AspNetCore`
- HealthChecks: `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` (DbContext check)

### Continuous Integration (CI)
- GitHub Actions workflow: `.github/workflows/ci.yml`.
- Triggers on pushes to `main`, `develop`, and `feat/*`, `fix/*`, `chore/*`, and on pull requests targeting `main`.
- Steps:
  - Setup Node.js and cache npm dependencies
  - Setup .NET (honors `global.json`) and cache NuGet restore
  - Restore solution and verify EF tooling/migrations list
  - Build in Release with `-warnaserror` (0 warnings enforced)
  - Run tests with coverage and upload coverage artifacts

### Next Steps (tracked by issues)
- Tailwind CSS setup and integration (#16)
- Baseline NuGet dependencies (#18) — added
- App settings and environment variable mapping (#19)
