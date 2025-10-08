# Deployment

This project ships release artifacts and deploys to Azure App Service when a GitHub Release is created.

## Releases and Installers

- On creating a GitHub Release, CI builds two MSI installers using WiX v4:
  - `helpdesk-server-<version>-win-x64.msi`
  - `helpdesk-server-<version>-win-arm64.msi`
- These installers package the published ASP.NET Core server into `Program Files\AI Helpdesk Server`.

## Azure Deployment (CD)

When a release is created, the workflow also deploys the server to Azure App Service if the following repository secrets are configured:

- `AZURE_WEBAPP_NAME`: Name of the target App Service
- `AZURE_WEBAPP_PUBLISH_PROFILE`: Publish profile XML content (from Azure Portal)

The deploy job runs `dotnet publish` and pushes the output to the specified App Service using `azure/webapps-deploy`.

## Default Admin User (Azure/Production)

On first run, the app seeds required roles and can optionally create a default Admin user based on environment configuration. Use this to bootstrap access after a new deployment.

Recommended approach (Azure App Service):

- In the Azure Portal, go to your App Service → Configuration → Application settings and add:
  - `Identity__DefaultAdmin__Email` = the admin email you control (e.g., ops@your-msp.com)
  - `Identity__DefaultAdmin__Password` = a strong temporary password
- Save and restart the app. On startup, the app will:
  - Create the user if it doesn’t exist and assign the `Admin` role.
  - If the user already exists, ensure it has the `Admin` role.
  - It will not overwrite an existing user’s password.

Azure CLI example:

```
az webapp config appsettings set \
  -g <resource-group> -n <app-service-name> \
  --settings \
  Identity__DefaultAdmin__Email=ops@your-msp.com \
  Identity__DefaultAdmin__Password='REPLACE-With-A-Strong-Temp-Password'
```

Operational guidance:

- Sign in at `/login` with the configured credentials, then immediately change the password from Admin → Users.
- After bootstrapping, remove `Identity__DefaultAdmin__Password` from App Settings (keep the email if you want the role check to persist) to avoid storing sensitive values longer than necessary.
- If seeding fails due to password policy (stronger policy configured), create the user via Admin → Users, or temporarily relax the policy in configuration, restart, then revert.
- Changing these settings later does not update existing users. To seed an additional admin, set a new `Identity__DefaultAdmin__Email` value and restart.

Container deployments:
- Provide the same environment variables to the container runtime (e.g., App Service for Containers, Kubernetes). The app reads both `Identity:DefaultAdmin:*` and `Identity__DefaultAdmin__*` formats.

## Local MSI Build (optional)

On Windows, you can build MSIs locally:

```
powershell -ExecutionPolicy Bypass -File installer/wix/build.ps1 -Runtime win-x64
powershell -ExecutionPolicy Bypass -File installer/wix/build.ps1 -Runtime win-arm64
```

Artifacts are written to `artifacts/msi/`.

Notes:
- The script installs the WiX v4 CLI as a dotnet tool if missing.
- The MSI packaging no longer uses the WiX "heat" CLI (removed in WiX v4). Instead, the script generates the `Files.wxs` fragment directly in PowerShell to preserve the published directory structure. No additional WiX extensions are required.
- The generated `Files.wxs` uses a WiX variable `$(var.PublishDir)` for file `Source` paths, which is passed at build time via `wix build -d PublishDir="<path>"`. The PowerShell script intentionally escapes the `$` to avoid evaluation by PowerShell.

## App Service Configuration

Set application settings in Azure App Service → Configuration → Application settings. The app reads both `Section:Key` (colon) and `Section__Key` (double underscore) formats; the examples below use double underscores.

Minimum settings:

```
ASPNETCORE_ENVIRONMENT=Production
ConnectionStrings__Default=DataSource=helpdesk.db

# Optional: Azure Blob Storage for attachments and avatars
Storage__Blob__ConnectionString=<blob-connection-string>
Storage__Blob__ContainerName=attachments
# OR use ServiceUri + SAS
# Storage__Blob__ServiceUri=https://<account>.blob.core.windows.net
# Storage__Blob__SasToken=?sv=...
# OR use Managed Identity
# Storage__Blob__ServiceUri=https://<account>.blob.core.windows.net
# Storage__Blob__UseManagedIdentity=true

# Optional: local file storage fallback (when Blob not configured)
# Attachments root
Storage__Local__Root=/home/site/wwwroot/blobstore
# Avatars root (defaults to ./blobstore-dev if not set)
Storage__Avatar__Root=/home/site/wwwroot/blobstore

# Avatar upload validation (images only by default; 2 MB max)
Avatars__MaxFileSizeBytes=2097152
Avatars__AllowedContentTypes__0=image/png
Avatars__AllowedContentTypes__1=image/jpeg
Avatars__AllowedContentTypes__2=image/gif
Avatars__AllowedContentTypes__3=image/webp
Avatars__AllowedContentTypes__4=image/svg+xml
Avatars__AllowedExtensions__0=.png
Avatars__AllowedExtensions__1=.jpg
Avatars__AllowedExtensions__2=.jpeg
Avatars__AllowedExtensions__3=.gif
Avatars__AllowedExtensions__4=.webp
Avatars__AllowedExtensions__5=.svg

# Data Protection keys (persist across restarts/scale events)
DataProtection__Directory=/home/data-protection-keys

# Rate limiting for anonymous public ticket creation
RateLimiting__PublicTickets__PermitLimit=5
RateLimiting__PublicTickets__WindowSeconds=60

# Observability (Azure Monitor OpenTelemetry)
APPLICATIONINSIGHTS_CONNECTION_STRING=InstrumentationKey=...;IngestionEndpoint=...
# or
# AzureMonitor__ConnectionString=InstrumentationKey=...;IngestionEndpoint=...

# Bootstrap a default admin (remove password after first sign-in)
Identity__DefaultAdmin__Email=ops@your-msp.com
Identity__DefaultAdmin__Password=REPLACE-With-A-Strong-Temp-Password
```

Notes:
- When running on App Service, if `DataProtection__Directory` is not set, the app defaults to `/home/data-protection-keys`. Ensure the directory exists; the app will create it on startup.
- Readiness health checks validate the database and, when configured, Azure Blob Storage. Blob settings are optional; when absent, the Blob health check reports healthy with a message of "not configured".
- The default database is SQLite; you can supply a PostgreSQL connection string via `ConnectionStrings__Default` to switch providers.

Avatar storage behavior:
- When Azure Blob is configured, avatar images are stored in the configured container under `avatars/agents/{userId}/...` and the API returns the blob URL.
- When Blob is not configured, avatars are stored on the local filesystem under `Storage__Avatar__Root` (default `./blobstore-dev`). The API returns a `file://` URI to the stored image for development usage.

### Avatar Storage Quickstart

- Recommended (production): Azure Blob Storage with either SAS or Managed Identity.
  - Set `Storage__Blob__ServiceUri=https://<account>.blob.core.windows.net` and either `Storage__Blob__SasToken` or `Storage__Blob__UseManagedIdentity=true`.
  - Use a dedicated container (e.g., `attachments`) and the default subpaths created by the app (`attachments/...`, `avatars/...`).
- Local/dev: filesystem storage
  - Set `Storage__Local__Root` and `Storage__Avatar__Root` (or accept defaults). These paths should be writable by the App Service user when used in Linux containers or App Service.
- Security tips
  - Keep `Avatars__AllowedContentTypes` and `Avatars__AllowedExtensions` restricted to image types. If you do not need SVG, remove `image/svg+xml` and `.svg` to reduce XSS risk in some viewers.
  - Enforce `Avatars__MaxFileSizeBytes` to a small maximum (default 2 MB). Consider virus scanning on uploaded files when enabling attachments broadly.
  - Prefer private containers and generate short‑lived access (SAS) if avatars must be served publicly; otherwise serve via the app.

## Health Checks

- Endpoints:
  - `/healthz/live` – liveness (no dependencies)
  - `/healthz/ready` – readiness (database and Blob, when configured)
- App Service Health Check: set the path to `/healthz/ready` so unhealthy instances are removed from the load balancer.
- CI/CD smoke tests should probe `/healthz/ready` after deploy.

## Data Protection Keys

ASP.NET Core Data Protection secures cookies and encrypts sensitive values (e.g., environment secrets) at rest.

- Persist keys to a shared location to avoid cookie invalidation on restarts and scale-out:
  - App Service (Linux): set `DataProtection__Directory=/home/data-protection-keys`.
  - Containerized: mount a volume and point `DataProtection__Directory` to the mounted path.
- For production hardening, consider external key storage (e.g., Azure Blob protected with Key Vault). The current build uses filesystem persistence; Blob/KeyVault integration may be introduced later.

## Observability (Azure Monitor)

When `APPLICATIONINSIGHTS_CONNECTION_STRING` or `AzureMonitor__ConnectionString` is provided, the server enables Azure Monitor OpenTelemetry and emits traces, metrics, and logs.

- No code changes are required; the SDK is already referenced and wired.
- Verify by checking that `/healthz/live` returns 200 with telemetry enabled and disabled (tests cover both paths).

## Containerized App Service

When deploying a container image to App Service for Containers:

- Set `WEBSITES_PORT` to the port your container exposes.
- Configure the Health Check path to `/healthz/ready`.
- Provide the same environment variables as above via App Settings.

## AI / OpenAI Configuration

The server includes a typed client for OpenAI, disabled by default. Enable it by providing an API key. Configuration supports both `:` and `__` separators; examples use env-style with `__`.

Minimum settings:

```
# Required to enable the OpenAI client
OPENAI_API_KEY=sk-...

# Optional tuning
AI__Model=gpt-4o-mini
AI__TimeoutSeconds=20
```

Notes:
- When `OPENAI_API_KEY` is not set, the app registers a no-op OpenAI client so features depending on AI can be disabled cleanly without code changes.
- The client uses a conservative timeout and a small exponential backoff retry for transient failures. Prompts and user content are not logged; only high-level events and model name are included in logs.

### Security and Cost Considerations

- Secrets handling
  - Store `OPENAI_API_KEY` only in Azure App Service Application settings (or equivalent secret store); never commit keys to source control.
  - Limit access to App Settings to administrators; rotate keys periodically. The application never logs the API key.
  - Prefer staging the key and enabling AI in a non‑production slot/instance first to validate behavior.
- Cost control
  - Model choice impacts cost and latency. `gpt-4o-mini` is a good default for low cost; switch models consciously and test quality vs. spend.
  - Keep prompts lean. Use KB retrieval to ground responses instead of sending long free‑form histories.
  - Use the feature flags to gate background usage: keep `AI__Enabled=false` and `AiTriage__Enabled=false` by default; enable gradually. Tune `AiTriage__IntervalSeconds` and `AiTriage__MaxTicketsPerRun` to cap throughput.
  - Consider setting lower `AI__TimeoutSeconds` to reduce retries and overly verbose outputs.
- Privacy and compliance
  - Ticket content sent to OpenAI may contain customer data. Ensure your organization’s privacy notice covers this usage. Disable AI in jurisdictions or accounts that require it.
  - Do not include secrets or credentials in prompts. The system avoids logging prompts, but admins should still avoid pasting sensitive values into tickets.
  - The server redacts common PII/secrets before any model call and enforces a prompt size cap via `AiSafety:MaxPromptChars` (default 2000). See `docs/security/llm-prompt-hygiene.md` for the full checklist.

### Global AI Feature Flag

Control all AI features (background workers and admin UI) per environment:

```
AI__Enabled=false
```

Behavior:
- When `AI__Enabled=false` (default), the AI triage background worker is not registered and the Admin → AI Agents UI is hidden and page is disabled.
- When `AI__Enabled=true`, the AI triage worker is registered, but it still requires `AiTriage__Enabled=true` to actively process tickets. This two-step enablement allows safely wiring the feature before activating automation.

### AI Triage Worker

Control the background triage loop that reviews unassigned New tickets and applies AI actions:

```
AiTriage__Enabled=false
AiTriage__IntervalSeconds=60
AiTriage__MaxTicketsPerRun=5
```

When disabled (default), the worker remains idle. Enable in non-production environments first to validate behavior.

Migration note
- This feature introduces the `AiAgentProfiles` table. Review `docs/migrations/2025-10-ai-agents-phase1.md` for upgrade and rollback steps.
