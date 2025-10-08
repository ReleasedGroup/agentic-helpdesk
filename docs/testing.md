# Testing Guide

Status: Initial baseline (Sep 28, 2025)

This guide explains how tests are organized and how to run them locally with coverage. It complements the Technical Specification §13.

## Goals
- Fast feedback on core behaviors with minimal flakiness.
- Clear conventions and isolated tests by default.
- Actionable coverage reporting to guide contributions.

## Projects and Tools
- Unit + mixed tests: `tests/Helpdesk.Tests` (xUnit + FluentAssertions)
- Server integration tests: `tests/Helpdesk.IntegrationTests` (WebApplicationFactory)
- Target framework: `net9.0`
- Integration harness: `Microsoft.AspNetCore.Mvc.Testing` with `WebApplicationFactory<Program>`
- Coverage: `coverlet.collector` via `--collect:"XPlat Code Coverage"`

## Running Tests
- Build: `dotnet build ai-helpdesk.sln`
- All tests: `dotnet test ai-helpdesk.sln`
- With coverage: `dotnet test --collect:"XPlat Code Coverage"`

Coverage output is written to a Cobertura XML file, e.g.:
`tests/Helpdesk.Tests/TestResults/<run-id>/coverage.cobertura.xml`

## Conventions
- File naming: `<Area>/<Subject>Tests.cs`
- Method naming: describe behavior (e.g., `Public_Create_Then_Get_List_Detail`).
- Use Arrange/Act/Assert; avoid shared mutable state. Prefer in‑method seeding or a small builder when clarity improves.

## Integration Tests

- Preferred location for new server integration tests is `tests/Helpdesk.IntegrationTests` which provides a `WebApplicationFactory<Program>` harness that spins up the full ASP.NET Core host against an isolated SQLite file per test run.

- Each test run creates a unique SQLite database file path and applies EF Core migrations via `Database.Migrate()` to bootstrap schema.
- Seed minimal entities only. Example patterns can be found in `Api/TicketApiTests.cs` and `Services/EmailDispatcherTests.cs`.
- Avoid external dependencies. Azure Storage and SMTP are abstracted; tests either rely on the local dev fallback (e.g., local blob folder) or fake interfaces like `IEmailSender`.

### Smoke example

An example test (`HealthzLiveTests`) asserts that `GET /healthz/live` returns 200, verifying the host boots with baseline services configured.

### AI triage example

`AiTriageIntegrationTests` demonstrates running the AI triage pipeline end‑to‑end using `WebApplicationFactory` with a disposable SQLite database. The test replaces `IOpenAiClient` with a fake that returns deterministic JSON (e.g., `{"action":"comment"}` or `{"action":"resolve"}`), seeds an enabled AI Agent profile, creates a `New` ticket, and invokes `IAiTriageService.ProcessAsync`. It then asserts that an internal AI ticket message is created and, for a `resolve` action, that the ticket status transitions to `Resolved`. Background workers are disabled via configuration to keep the test deterministic.

## What to Test
- Tickets API: public creation, list/detail, add message; account scoping enforced via `customerAccountId`.
- Attachments API: multipart upload and listing; verify metadata is returned.
- Knowledge API: CRUD semantics; title trimming and tag normalization.
- Security: CSP and core headers present on `/`; rate limiting behavior on public endpoints.
- Health: `/healthz/live` and `/healthz/ready` return 200 when dependencies are healthy.
- Services: email outbox workflow (`EmailDispatcher`) happy path + retry/backoff.

## Coverage Targets
- Prioritize covering the areas you touch in a PR; add or update tests accordingly.
- As the test suite matures, CI will introduce minimum thresholds for changed lines and overall project (tracked in issue #29).

## Troubleshooting
- Mismatched SDK: ensure .NET SDK `9.0.305` is installed (see `global.json`).
- Database lock errors on Linux/macOS: integration tests use unique file paths to mitigate; if issues persist, delete `tests/Helpdesk.Tests/bin` and `obj` and rerun.
- Flaky tests: avoid clock‑sensitive assertions; prefer `BeOnOrAfter`/`BeAfter` with tolerances where appropriate.

## Next Steps (tracked)
- Coverage annotations on PRs (later enhancement).
- Playwright E2E for core flows once UI stabilizes.
