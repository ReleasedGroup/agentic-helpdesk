# API Documentation

Minimal API surface for the MVP. Most endpoints are rooted at `/api`. Unless noted, requests and responses use JSON, and endpoints require an explicit `customerAccountId` either in the body or as a query parameter to enforce account‑level scoping.

Types are defined in `src/Shared/Contracts/*` and referenced below by name.

## Health & Meta
- Liveness
  - `GET /healthz/live`
  - Response: `200 OK` when the process is healthy (no external checks).
- Readiness
  - `GET /healthz/ready`
  - Response: `200 OK` when DB (and Blob if configured) are reachable; `503` otherwise.
- Antiforgery helper
  - `GET /antiforgery/token`
  - Response: `{ token: "..." }` and a `Set-Cookie` header to establish the antiforgery cookie. Useful for integration tests or non‑Blazor clients.

## Authentication
- Login (local auth)
  - `GET /auth/login` or `POST /auth/login`
  - Form/body fields: `email`, `password`
  - Response: `302` redirect (GET) or `200/401` depending on handler flow. Cookie‑based auth in Phase 1.
- Logout
  - `POST /auth/logout`
  - Response: `204 No Content` (requires authentication)
- Current user
  - `GET /auth/me`
  - Response: `200 OK { name }` when authenticated; `401` when not.

## Notifications
- List notifications
  - `GET /api/notifications?userId=<GUID>&unreadOnly=false&page=1&pageSize=50`
  - Response: array of `{ id, recipientUserId, kind, payload, unread, createdAt }`
- Mark as read
  - `POST /api/notifications/{id}/read?userId=<GUID>`
  - Response: `204 No Content`

### Real-time (SignalR)
- Hub: `/hubs/notifications`
- Register: client invokes `Register(userId: Guid, customerAccountId: Guid)` to join groups `user:{userId}` and `tenant:{customerAccountId}`.
- Server emits on method `Notify(kind: string, message: string)`:
  - `ticket.updated` broadcast to `tenant:{customerAccountId}` when tickets are created/updated/messages/attachments.
  - `ticket.assigned` to `user:{userId}` when a ticket is assigned via update.

## Tickets
- Create ticket (public/anonymous)
  - `POST /api/public/tickets`
  - Body: `PublicTicketCreateRequest { email, title, description? }`
  - Resolution: Email domain is used to resolve Customer Account (case-insensitive). If no match, a new account is created automatically.
  - Response: `PublicTicketCreateResponse { id, number, customerAccountId, title }`
- List tickets
  - `GET /api/tickets?customerAccountId=<GUID>&status=<New|Open|Pending|Resolved|Closed>&priority=<Low|Medium|High|Urgent>&assignee=<GUID>&unassigned=true|false&q=<text>&page=1&pageSize=50`
  - Filters:
    - `status`, `priority` accept case-insensitive enum values.
    - `assignee` filters by assigned user id; `unassigned=true` shows only unassigned.
    - `q` performs a case-insensitive contains search across `title` and `description`.
  - Response: `TicketListItem[]`
- Ticket detail
  - `GET /api/tickets/{id}?customerAccountId=<GUID>`
  - Response: `TicketDetail`
- Add message
  - `POST /api/tickets/{id}/messages`
  - Body: `AddMessageRequest { customerAccountId, body, visibility = Public|Private, authorType = Agent|Customer }`
  - Response: `204 No Content`

- Create ticket (agent/admin)
  - `POST /api/tickets`
  - Body: `TicketCreateRequest { customerAccountId, title, description?, priority?, assignedToUserId? }`
  - Response: `TicketCreateResponse { id, number, customerAccountId, title, status, priority }`

- Update ticket (agent/admin)
  - `PUT /api/tickets/{id}`
  - Body: `TicketUpdateRequest { customerAccountId, title?, description?, status?, priority?, assignedToUserId? }`
  - Response: `204 No Content`

### Ticket enums
- Status: `New`, `Open`, `Pending`, `Resolved`, `Closed` (default: `New`)
- Priority: `Low`, `Medium`, `High`, `Urgent` (default: `Medium`)

API serializes enums to strings in responses and accepts case‑insensitive strings in filters/requests where applicable.

## Attachments
- Upload attachment
  - `POST /api/tickets/{id}/attachments`
  - Content: `multipart/form-data`
    - Fields: `customerAccountId` (text), `file` (file content)
  - Validation:
    - Size limit: `Attachments:MaxFileSizeBytes` (default 10 MB)
    - Allowed MIME types: `Attachments:AllowedContentTypes`
    - Allowed file extensions: `Attachments:AllowedExtensions`
  - Response: `AttachmentDto { id, ticketId, customerAccountId, fileName, contentType?, blobUri, size, createdAt }`
- List attachments
  - `GET /api/tickets/{id}/attachments?customerAccountId=<GUID>`
  - Response: `AttachmentDto[]`
 - Public flow: first create a ticket via `POST /api/public/tickets`, then upload one or more attachments to the returned `id` with the same `customerAccountId`.

## Knowledge Base
- List/search articles
  - `GET /api/kb/articles?customerAccountId=<GUID>&q=text&tags=a,b&publishedOnly=false&page=1&pageSize=50`
  - Scoping: when `customerAccountId` is provided, results include global articles and those for that account; otherwise global only.
  - Search: `q` performs a case-insensitive contains search (ILIKE-style) across `title` and `content`. `tags` is a comma-separated list matched case-insensitively.
  - Response: `KnowledgeArticleDto[]`
  
- Get article
  - `GET /api/kb/articles/{id}?customerAccountId=<GUID>`
  - Response: `KnowledgeArticleDto`
- Create article
  - `POST /api/kb/articles`
  - Body: `KnowledgeArticleCreateRequest { title, content, tags?, published?, customerAccountId? }`
  - Response: `KnowledgeArticleDto`
- Update article
  - `PUT /api/kb/articles/{id}`
  - Body: `KnowledgeArticleUpdateRequest { title?, content?, tags?, published?, customerAccountId? }`
  - Response: `KnowledgeArticleDto`
- Delete article
  - `DELETE /api/kb/articles/{id}?customerAccountId=<GUID>`
  - Response: `204 No Content`

## Customer Environment
- Create environment item
  - `POST /api/env/items`
  - Body: `EnvironmentItemCreateRequest { customerAccountId, name, kind, properties?, secrets? }`
  - Response: `EnvironmentItemDto` (secrets are not returned; only keys)
- List environment items
  - `GET /api/env/items?customerAccountId=<GUID>&kind=Server|NetworkDevice&q=text&page=1&pageSize=50`
  - Response: `EnvironmentItemDto[]` (with `secretKeys` only)
- Get environment item
  - `GET /api/env/items/{id}?customerAccountId=<GUID>`
  - Response: `EnvironmentItemDto`
- Update environment item
  - `PUT /api/env/items/{id}?customerAccountId=<GUID>`
  - Body: `EnvironmentItemUpdateRequest { name?, kind?, properties? }`
  - Response: `204 No Content`
- Delete environment item
  - `DELETE /api/env/items/{id}?customerAccountId=<GUID>`
  - Response: `204 No Content`
- Set secret value (upsert)
  - `POST /api/env/items/{id}/secrets?customerAccountId=<GUID>`
  - Body: `EnvironmentSecretSetRequest { key, value }`
  - Response: `204 No Content`
- Delete secret key
  - `DELETE /api/env/items/{id}/secrets/{key}?customerAccountId=<GUID>`
  - Response: `204 No Content`
- Link environment item to a ticket
  - `POST /api/tickets/{id}/env-items`
  - Body: `TicketEnvironmentLinkRequest { customerAccountId, environmentItemId }`
  - Response: `204 No Content`
- List environment items linked to a ticket
  - `GET /api/tickets/{id}/env-items?customerAccountId=<GUID>`
  - Response: `EnvironmentItemSummary[]`

## Settings (Admin)
- List settings (no values returned)
  - `GET /api/settings`
  - Response: `SettingSummary[]` where `SettingSummary { key, createdAt, updatedAt }`
- Create/Update a setting value (encrypted at rest)
  - `POST /api/settings`
  - Body: `SettingSetRequest { key, value }`
  - Response: `204 No Content`

## Users (Admin)
- List users
  - `GET /api/users?q=text`
  - When `q` is provided, filters users by case-insensitive contains on `email` and `userName`.
  - Response: `UserSummary[]` where `UserSummary { id, email, userName, roles[], createdAt }`
- Invite a new user
  - `POST /api/users/invite`
  - Body: `UserInviteRequest { email, roles[] }` (roles limited to `Agent` and `Admin`)
  - Response: `UserInviteResponse { id, email, roles[], temporaryPassword }`
- Set a user's roles
  - `POST /api/users/{id}/roles`
  - Body: `UserRolesUpdateRequest { roles[] }` (replaces Agent/Admin roles)
  - Response: `UserSummary`
- Reset or set a user's password
  - `POST /api/users/{id}/password`
  - Body: `UserPasswordResetRequest { newPassword? }` (if omitted/null, a temporary password is generated)
  - Response: `UserPasswordResetResponse { password, generated }` (password is shown once)
- Delete a setting
  - `DELETE /api/settings/{key}`
  - Response: `204 No Content`

## AI Agents (Admin)
- List agents
  - `GET /api/ai/agents`
  - Response: `AiAgentSummary[]`
- Create agent
  - `POST /api/ai/agents`
  - Body: `AiAgentCreateRequest { email, name, description?, customerAccountId?, provider?, model?, systemPrompt? }`
  - Response: `AiAgentSummary`
- Update agent
  - `PUT /api/ai/agents/{id}`
  - Body: `AiAgentUpdateRequest { name, description?, isEnabled, provider?, model?, systemPrompt? }`
  - Response: `AiAgentSummary`
- Delete agent
  - `DELETE /api/ai/agents/{id}`
  - Response: `204 No Content`
- Upload avatar
  - `POST /api/ai/agents/{id}/avatar`
  - Content: `multipart/form-data` with `file`
  - Validation: constrained by `Avatars:*` settings (images only; default 2 MB)

## AI Actions (Model Output)
LLM responses that trigger automated behavior must be strict JSON with this shape. The DTO is `AiAction` in `src/Shared/Contracts/AiActions.cs`.

```
{
  "action": "comment" | "resolve" | "assign" | "defer",
  "content"?: string,
  "kbLinks"?: string[],
  "reason"?: string
}
```

Server-side validation and prompt helpers live in `src/Server/AI/AiActionParser.cs`:
- `ActionJsonSchema` exposes a JSON Schema used in prompts
- `BuildSystemPrompt()` returns a system prompt instructing the model to emit only valid JSON
- `Parse(string)` defensively extracts and validates the JSON; on any error, it returns a safe fallback `{ action: "defer", reason: "..." }`
  - Response: `AiAgentAvatarUploadResponse { avatarImageUrl }`

## Customers (Admin)
- List customers
  - `GET /api/customers?q=text&page=1&pageSize=50`
  - Response: `CustomerSummary[]` where `CustomerSummary { id, name, status, domains[], createdAt }`
- Create customer
  - `POST /api/customers`
  - Body: `CustomerCreateRequest { name, status? }` (default status `Active`)
  - Response: `CustomerSummary`
- Update customer
  - `PUT /api/customers/{id}`
  - Body: `CustomerUpdateRequest { name, status }`
  - Response: `CustomerSummary`
- Delete customer
  - `DELETE /api/customers/{id}` (fails with `409` if the account has tickets)
  - Response: `204 No Content`
- List domains for a customer
  - `GET /api/customers/{id}/domains`
  - Response: `CustomerDomainDto[]` where `CustomerDomainDto { id, customerAccountId, domain, createdAt }`
- Add a domain to a customer
  - `POST /api/customers/{id}/domains`
  - Body: `CustomerDomainCreateRequest { domain }` (stored lowercase; unique across all customers)
  - Response: `CustomerDomainDto`
- Delete a domain from a customer
  - `DELETE /api/customers/{id}/domains/{domainId}`
  - Response: `204 No Content`

Public ticket creation resolves the customer by matching the email's domain against the Customers' domains. If no match is found, a new customer and domain are created automatically.

## Errors
- Errors return RFC 7807 ProblemDetails where possible with `traceId` and `nodeId` extensions.
- The application customizes ProblemDetails in `src/Server/Program.cs` via `AddProblemDetails(options => CustomizeProblemDetails ...)`, see also the design notes in `docs/technical.md` (section “ProblemDetails Customization”).
- Common HTTP codes: `400` validation errors, `401/403` access issues (future auth), `404` not found, `429` rate‑limited (public ticket creation), `500` server errors.

Example ProblemDetails payload (truncated):

```
{
  "type": "about:blank",
  "title": "Expected multipart/form-data",
  "status": 400,
  "traceId": "00-8f2...-01",
  "nodeId": "web-01"
}
```

## Authentication & Authorization
- Phase 1: local authentication pending; most endpoints are open in development and covered by unit/integration tests.
- Phase 2: Microsoft Entra ID integration and role‑based authorization.
