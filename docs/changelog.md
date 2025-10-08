## Changelog

Status date: October 1, 2025

- feat(ui): Rebrand default UI accents to a rich purple theme by overriding Tailwind `indigo` and `sky` color scales. Existing utility classes now render as purple without touching component code. Added a unit test asserting compiled CSS includes the purple palette for `.bg-indigo-600` and `.text-sky-700`. Closes #246.

- chore(ai): Draft release notes, migration guide, and a demo script for AI Agents Phase 1. See `docs/releases/ai-agents-phase-1.md`, `docs/migrations/2025-10-ai-agents-phase1.md`, and `scripts/demo-ai-agents-phase1.sh`. Closes #220.

- fix(auth): Seed AI role if missing and prevent AI users from authenticating via normal login flows. AI accounts are service principals only (assignable to tickets, usable by automation) and cannot sign in to the UI. Added an integration test to ensure AI login is blocked. Closes #204.

- fix(ticket-detail): Make Ticket Detail actions reliable. Status Save and Assign now work consistently, and posting a new message no longer triggers antiforgery errors in some Blazor Server circuit contexts. `AntiforgeryHandler` now attaches verification tokens for all unsafe HTTP methods, including API calls, and falls back to fetching a token when `HttpContext` is unavailable. Updated User Guide. Closes #191.

- fix(kb-public): Public Knowledge Base now reliably loads published articles on initial render and supports deep-link filters via query string (customerAccountId, q, category, tags, publishedOnly). Prevents base-address issues in SSR/test environments. Closes #184.

- fix(antiforgery): Posting a new ticket message could fail with “A valid antiforgery token was not provided” in some Blazor Server circuit contexts where `HttpContext` is unavailable. `AntiforgeryHandler` now falls back to fetching a token from `GET /antiforgery/token` and attaches both the header and antiforgery cookie for unsafe HTTP methods. Added a unit test for the fetch path. Closes #183.

- fix(kb-public): Public Knowledge Base now loads articles reliably and shows category tiles for easy browsing (computed client-side from the article list). Updated the public KB page to render category tiles and filter by clicking a tile. Updated User Guide. Closes #177.

- fix(httpclient): Prevent runtime crash when configuring the server `HttpClient` from contexts without a Blazor circuit by avoiding resolving scoped `NavigationManager` from the root provider; safely prefer `HttpContext` and guard `NavigationManager` lookup. Adds documentation and verified via integration tests (Agent/Admin/Public pages). Closes #172.

- fix(web): Remove legacy homepage script references and assert strict CSP in tests. Added integration test to ensure homepage does not include `functions.js`/`gethtml.js` and only loads `app.js` and Blazor. Strengthened security header test to assert `unsafe-eval` is not permitted. Closes #161.


- fix(ticket): Use Markdown editor for Agent Ticket message composer (matching the public New Ticket form) and enable the Post Message button. Added UI tests and updated Agent UI guide. Closes #156.

- fix(ticket): Make Ticket Edit assignee a searchable user field backed by server-side filtering (`GET /api/users?q=`), matching the customer search UX on Agent Queue. Updated UI guide and added API test for user filtering. Closes #155.

- fix(agent-queue): Replace raw `User Id` GUID field with a searchable user combobox for the "Mine" view on Agent Queue. Type an email or name to filter users; selecting a user sets the assignee filter. Updates README and User Guide. Closes #154.

- fix(ui): Add responsive mobile navigation with a header hamburger button that opens a slide-out drawer on small screens. Updated integration tests to assert presence of the hamburger button and updated User Guide navigation section. Closes #153.

- fix(agent-queue): Restyle Agent Queue with Tailwind, add live customer search combobox, auto-load open tickets by default (new `openOnly` filter on `/api/tickets`), and wire filter changes to load without form posts. Updated tests for ticket listing filters and UI antiforgery expectations. Closes #144.

- feat(ui): Remove Bootstrap and implement Tailwind-based layout and navigation. Converted Main layout and NavMenu to Tailwind utility classes, tightened CSP (no 'unsafe-inline' for styles), and added an integration test to ensure no Bootstrap assets are referenced. Closes #142.

- feat(admin): Enable all actions on Admin → Customers page. Added UI to remove customer domains and delete customers (with conflict protection when tickets exist). Updated tests for domain/customer deletion and User Guide/README. Closes #140.

- docs(user): Add Agent basics to User Guide covering queues, filters, ticket detail, attachments, and Knowledge Base linking. Linked from README. Closes #49.

- fix(kb): Saving Knowledge Base articles now provides clear validation feedback when Title/Content are missing or API returns an error. Added Category filter and column to Agent → Knowledge Base and updated docs. Closes #138.


- feat(admin): Customers CRUD and multi-domain mapping. Public ticket creation now resolves Customer Accounts by matching the requestor's email domain against configured Customer Domains; unknown domains auto-create a Customer and Domain. New Admin UI at `/admin/customers` and API under `/api/customers`. Closes #130.

- fix(kb): Prevent antiforgery errors when creating or searching Knowledge Base by avoiding HTML form POSTs on Agent KB pages and auto-attaching antiforgery tokens for API calls. Added `/antiforgery/token` helper and an integration test. Closes #132.
 - security(ai): Add LLM prompt hygiene & safety checklist; enforce prompt size cap via `AiSafety:MaxPromptChars` and truncate long snippets in AI triage context. Added unit test for truncation. Closes #219.

- fix(ui): Public New Ticket page was rendered non-interactive, so the “Submit Ticket” button appeared to do nothing. Added `@rendermode InteractiveServer` and a unit test to prevent regressions. Closes #129.

- fix(ui): Agent Queue "Load" action now uses a client-side click handler instead of a form submit to avoid antiforgery validation errors seen during queue loading. Added integration tests to verify non-form submission. Closes #122.

- fix(ui): Standardize EditForm submission on Agent pages (Queue, Notifications) to avoid runtime errors during initial render and submission; add integration smoke tests for Agent/Admin pages. Closes #123.

- feat(notifications): Add SignalR hub (`/hubs/notifications`) for real-time ticket updates and assignments; add DB notification on assignment; update Agent pages with toasts. (Closes #43)

- feat(api): Ticket API add agent/admin create and update endpoints; extend shared contracts; add tests; update API docs. (Closes #32)

- feat(test): Add dedicated Server integration test project (`tests/Helpdesk.IntegrationTests`) with `WebApplicationFactory` harness and a smoke test for `GET /healthz/live`; update Testing Guide with conventions. (Closes #30)

- feat(data): Enforce Ticket aggregate foreign keys (Ticket.CustomerAccountId, Ticket.CreatedByUserId, Ticket.AssignedToUserId; TicketMessage.CustomerAccountId, TicketMessage.AuthorUserId) with EF Core; add tests for FK enforcement and API enum defaults (Status/Priority). (Closes #24)

- feat(data): Add `ICustomerAccountDao` with CRUD/search helpers and register in DI; configure non-unique index on `CustomerAccounts.Name`; add unit tests. (Closes #23)

- feat(infra): Add solution skeleton with Server, Shared, and Tests projects; wire references and ensure clean build and tests. Tracks infrastructure epic. (Closes #17)

- feat(auth): Define roles and claims anchors; register `AgentOrAdmin` policy; add Blazor UI guards and page authorization; add helper to read `CustomerAccountId` claim. (Closes #21)

Notes:
- Solution file `ai-helpdesk.sln` includes `Helpdesk.Server`, `Helpdesk.Shared`, and `Helpdesk.Tests`.
 - fix(antiforgery): Server-to-server API calls from Blazor components (e.g., posting a ticket message) failed CSRF validation. Updated `AntiforgeryHandler` to attach both the request verification header and the antiforgery cookie to outbound POST/PUT/PATCH/DELETE requests. Added unit test to prevent regressions. Closes #165.
- Build and tests run with 0 warnings on .NET SDK 9.0.305.

Auth details:
- Roles: `Helpdesk.Shared.Auth.AppRoles` (`Customer`, `Agent`, `Admin`, `AI` + `AgentOrAdmin` helper)
- Claims: `Helpdesk.Shared.Auth.AppClaimTypes.CustomerAccountId`
- Helper: `ClaimsPrincipalExtensions.TryGetCustomerAccountId`
- Policies: `Helpdesk.Server.Auth.AuthorizationPolicies.AgentOrAdmin`
- UI: `<AuthorizeView Roles="Agent,Admin">` in nav; `@attribute [Authorize(Policy = AuthorizationPolicies.AgentOrAdmin)]` on Agent pages; `<CascadingAuthenticationState>` in App.razor
