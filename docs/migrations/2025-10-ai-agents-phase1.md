## Migration Guide — AI Agents Phase 1

Applies to: October 2025 release introducing AI Agents and triage.

Schema Changes
- Adds table `AiAgentProfiles` (1:1 with `AspNetUsers` for AI users)
- Seeds default AI role and an example AI user/profile (disabled by default)

Pre‑requisites
- Back up your database (mandatory for production)
- Ensure dotnet SDK matches `global.json` (see repo root)
- Ensure the app can connect to your DB via `ConnectionStrings__Default`

Upgrade Steps (SQLite default)
1) Build and run migrations locally
   - `dotnet build`
   - `dotnet ef database update -p src/Server/Helpdesk.Server.csproj -s src/Server/Helpdesk.Server.csproj`
2) Deploy updated app bits
   - The app also runs `Database.Migrate()` on startup unless `DisableStartupMigrations=true`
3) Verify schema
   - Confirm table `AiAgentProfiles` exists and contains the seeded disabled profile
4) Configure feature flags (initially keep automation off)
   - `AI__Enabled=true`
   - `AiTriage__Enabled=false`
5) Optionally create and enable agents in Admin → AI Agents
6) Enable triage in a safe window
   - Start with conservative settings: `AiTriage__MaxTicketsPerRun=1`, longer `IntervalSeconds`

Rollback Considerations
- Application rollback (recommended)
  - Redeploy the previous app version and keep the upgraded database (forward‑compatible)
- Database rollback (last resort)
  - Identify the migration before `AddAiAgentProfile` using `dotnet ef migrations list`
  - Run `dotnet ef database update <previous_migration_name>`
  - Note: This drops `AiAgentProfiles` and any data therein
- Runtime kill‑switches
  - Set `AiTriage__Enabled=false` to immediately pause the background worker
  - Set `AI__Enabled=false` to disable AI features and UI entirely (worker unregistered on startup)

Validation Checklist
- Health endpoints pass: `/healthz/ready` and `/healthz/live`
- Admin → AI Agents page loads and lists (or allows creating) agents
- Background triage logs present only when enabled (`AI__Enabled=true` and `AiTriage__Enabled=true`)
- Ticket timelines show AI‑authored internal notes when triage runs

Notes
- Postgres/other providers: switch `ConnectionStrings__Default` to your provider and generate provider‑specific migrations as needed (see `docs/development.md`)
- Startup seeding creates an AI user that cannot sign in; it exists only for authorship/assignment

