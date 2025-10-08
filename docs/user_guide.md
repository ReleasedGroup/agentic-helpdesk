# User Guide

This guide explains how customers, agents, and admins use the Helpdesk. The current build focuses on core ticketing, knowledge base, notifications, and customer environment inventory.

## Home Page
- Navigate to `/` to see a Tailwind‑styled landing page introducing the product and providing quick links to the Agent Queue and Knowledge Base.

Navigation
- The sidebar includes icons for all entries.
- Public entries are labeled “New Ticket” and “Knowledge Base”.
- On larger screens, use the toggle button in the sidebar header to collapse the nav to an icon‑only rail; titles remain available via hover tooltips.
 - On small screens, use the hamburger button in the page header to open the navigation as a slide‑out drawer. Tap outside the drawer or the close button to dismiss.

Note: One MSP runs one instance. Within the instance, the MSP supports multiple customer organizations (“Customer Accounts”). Every action is scoped to the correct customer account.

## Roles
- Customer: Create a ticket (optionally anonymously) and add follow‑ups on own tickets.
- Agent: Triage and work tickets, add internal/public messages, link environment items, and use the Knowledge Base.
- Admin: Manage configuration and perform advanced maintenance activities.

## Sign In / Authentication
- Navigate to `/login` to sign in with local credentials. The form submits via POST to avoid leaking passwords in the URL.
- Default admin (local): `admin@example.com` / `Admin!12345`.
  - If you see "Invalid email or password", double‑check the password isn’t mistyped as `Admin!1234`.
- Sign out by clicking Logout in the navigation (posts to `/auth/logout`).
 - In development, the login page displays the configured default credentials (read from appsettings/env vars) to avoid drift.

## Customer – Create and Track Tickets
Customers can open tickets via the public endpoint (anonymous) or the portal (when available).

Create Ticket (Public API)
- Endpoint: `POST /api/public/tickets`
- Body: `{ "email": "you@company.com", "title": "Issue", "description": "Details" }`
- Resolution: The email domain maps to an existing Customer Account (by domain), or a new account is created automatically when no match is found.
- Response: `{ id, number, customerAccountId, title }`

Create Ticket (Public UI)
- Navigate to `/public/ticket`.
- Enter your email address, a title, and optional description.
- Rich editor: use the toolbar (B, I, U, bullets, numbers) to format the description using Markdown (underline uses inline HTML).
- Attach files: drag & drop, click to select, or paste images into the Attachments area. Files upload automatically after the ticket is created.
- Click Submit to create a ticket anonymously. Your ticket is scoped using the email domain.

Track Ticket
- List: `GET /api/tickets?customerAccountId=<GUID>`
- Detail: `GET /api/tickets/{ticketId}?customerAccountId=<GUID>`

Add a Follow‑up Message
- Endpoint: `POST /api/tickets/{ticketId}/messages`
- Body: `{ "customerAccountId": "<GUID>", "body": "More info", "visibility": "Public", "authorType": "Customer" }`

Attach a File
- Endpoint: `POST /api/tickets/{ticketId}/attachments`
- Multipart form data with fields:
  - `customerAccountId` (text)
  - `file` (file content)
- Public create flow: first call `POST /api/public/tickets`, then upload one or more attachments to the returned `id` using the endpoint above. The public New Ticket page handles this automatically after submission.

## Agent – Work Tickets
- List scoped tickets: `GET /api/tickets?customerAccountId=<GUID>` (optional filters: `status`, `assignee`, paging).
- View ticket detail: `GET /api/tickets/{id}?customerAccountId=<GUID>`.
- Add internal note or public reply: `POST /api/tickets/{id}/messages` with `visibility` set to `Private` or `Public` and `authorType` to `Agent`.
- Manage attachments:
  - In the UI, pick a file to upload; image files show a preview before upload and a progress bar during upload.
  - Attachments appear in the ticket’s list; image types render a thumbnail that links to the file.
  - API: `POST /api/tickets/{id}/attachments` (multipart upload) and `GET /api/tickets/{id}/attachments` (list).

## AI Assistance
- AI-labeled comments: Messages authored by an AI Agent display an “AI” badge next to the author in the ticket timeline. Private/internal notes display an “Internal” badge; use the “Show internal notes” toggle to include them.
- Default visibility: AI messages created by automated triage are Private by default for human-in-the-loop review. Agents can add public replies when ready.
- Resolution behavior: When confidence is high, the AI may mark a ticket Resolved. Customers or agents can re-open if the issue persists; add a follow-up message to continue the conversation.
- Escalation to humans: If the AI defers or lacks confidence, the system adds a Private AI note and leaves the ticket Open and unassigned for human triage. Agents can assign themselves and proceed normally.
- Knowledge base citations: AI responses may include KB links for transparency and self-service; links are visible where message visibility is Public.

Link Environment Items
- Create item: `POST /api/env/items` with properties (JSON string) and optional `secrets`.
- Link item to a ticket: `POST /api/tickets/{id}/env-items` with `{ customerAccountId, environmentItemId }`.
- List linked items: `GET /api/tickets/{id}/env-items?customerAccountId=<GUID>`.
- Manage item: update via `PUT /api/env/items/{id}?customerAccountId=<GUID>`, delete via `DELETE /api/env/items/{id}?customerAccountId=<GUID>`.
- Manage secrets: upsert via `POST /api/env/items/{id}/secrets?customerAccountId=<GUID>`, delete via `DELETE /api/env/items/{id}/secrets/{key}?customerAccountId=<GUID>`.

Ticket UI
- In Agent → Ticket Detail, open the Environment section and click "Link item". Choose an environment item for the same Customer Account and click Link. Linked items appear in the list and link to the Environment page.

Use Knowledge Base
- Search/list: `GET /api/kb/articles?customerAccountId=<GUID>&q=term&tags=a,b`.
- View: `GET /api/kb/articles/{id}?customerAccountId=<GUID>` (enforces scoping for account‑specific articles).
 - Agent UI: In the Knowledge Base page (`Agent → Knowledge Base`), you can filter by optional Customer Account Id, free‑text Search (matches title and content, case‑insensitive), Category (exact match, e.g., "Networking"), comma‑separated Tags, and toggle Published only. Click Load to refresh.
- Public UI: Navigate to `/public/kb` to browse/search published articles; optionally scope by `Customer Account Id`.
  - The public Knowledge Base shows category tiles. Click a category tile to filter the list to that category. Category counts reflect global articles and, when a `Customer Account Id` is provided, account-specific articles as well.
  - You can deep-link with query parameters to pre-populate filters, e.g.: `/public/kb?customerAccountId={GUID}&q=VPN&category=Networking&tags=vpn,network&publishedOnly=true`.

Notifications
- List for a user: `GET /api/notifications?userId=<GUID>` (prototype; future auth‑guarded).
- Mark read: `POST /api/notifications/{id}/read?userId=<GUID>`.

## Agent Basics
This section summarizes the day‑to‑day Agent workflow: queues, filters, ticket detail, attachments, and Knowledge Base linking.

Queues
- Open Agent Queue: `/agent/queue`.
- Columns include Number, Title, Status, Priority, Assignee, Updated.
- Use Load to refresh results after changing filters.
- For the "Mine" view, use the User filter’s searchable combobox to select an assignee by typing an email or name.

Filters
- Customer Account: choose the account context; all results are scoped by this selection to enforce tenant isolation.
- Status: filter by `New`, `Open`, `Pending`, `Resolved`, or `Closed`.
- Priority: filter by `Low`, `Medium`, `High`, `Urgent`.
- Assignee: filter by a specific user; enable Unassigned to show only tickets with no assignee.
- Search: enter free‑text to match Title and Description (case‑insensitive contains).
- Paging: adjust page and page size to navigate long lists.

Ticket Detail
- Open: click a ticket in the queue or navigate to `/agent/tickets/{id}?customerAccountId={accountId}`.
- Header: change `Status` and click Save; assign by searching for a user (email or name) and clicking Assign.
- Timeline: toggle Show internal notes to include Private messages; Public messages are visible to customers.
- Messages: add a message with `Public` or `Private` visibility. Antiforgery is handled automatically.
- Environment: view linked items; click Link item to select and link an Environment item for the same account.

Attachments
- Select a file in the Attachments card, then click Upload. Large images show an inline preview and an upload progress bar.
- After upload, click Load Attachments to refresh the list if needed. Image attachments render thumbnails; all attachments display size and a link (Blob URL when configured).
- API reference: see Attachments in `docs/api.md` for limits and validation rules.

Knowledge Base Linking
- From Ticket Detail, click Open KB for this account to search articles scoped to the ticket’s Customer Account.
- To reference an article in the ticket, copy the article link from the KB page and include it in a Public reply so the customer can follow it.
- There is no dedicated “link article to ticket” entity yet; linking is done via replies. Future work may add first‑class relationships between tickets and KB articles.

## Admin – Initial Setup
- Create and manage customer accounts at `/admin/customers`.
  - Create: enter a Name and Status, then Create.
  - Toggle status: click Toggle to switch between Active and Disabled.
  - Domains: add a domain with Add; remove a domain with the X button next to it.
  - Delete: remove a customer that has no tickets; deletion is blocked with a conflict when tickets exist.
- Configure storage and observability via environment variables. See `docs/deployment.md` and `docs/technical.md`.

### AI Agents
- Go to `/admin/ai-agents` to manage AI agent users and profiles.
- Create a new AI agent with Email, Name, and optional Description. Upload an avatar after creation.
- Edit an AI agent to update Name, Description, Provider/Model, and System Prompt. The System Prompt guides the AI’s behavior and is optional; leave blank to use the default runtime prompt.

### Settings
- Manage application settings at `/admin/settings`.
- Enter a `Key` (e.g., `OpenAI:ApiKey`) and `Value` to create/update. Values are encrypted at rest and never displayed.
- Existing keys are listed with created/updated timestamps and can be deleted.

### Users
- Go to `/admin/users` to manage users.
- Invite users by entering an email and selecting roles (Agent/Admin). A temporary password is generated and shown once; an email is sent when email is configured.
- Toggle roles for existing users using the checkboxes in the list.
- Reset password: click "Reset password" for a user to open a dialog. Enter a new password or leave empty to generate a temporary one. The new password is displayed once after confirmation.

## Authentication
- A login UI placeholder is available at `/login`. Authentication and authorization flows will be wired up in a later phase per requirements.

## Tips & Conventions
- Always include the `customerAccountId` query param or field where required to enforce account‑level scoping.
- Use private visibility for internal notes; public messages are visible to customers.
- Attachments are stored in Azure Blob Storage when configured, otherwise locally in dev/test.
- Secret values in environment items are never returned by APIs; only the secret keys are listed.

## Next Steps
- Portal UI flows, role‑based auth UX, and admin management screens.
- Swagger UI for interactive API exploration.
- Customer email notifications and status pages.
