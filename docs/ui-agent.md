# Agent UI – Quick Guide

This release introduces the Agent Queue with queue views, filters, search, and pagination alongside ticket detail and notifications.

## Pages

- `Agent Queue` (`/agent/queue`)
  - Customer Choice: type to live-search customers by name/domain, then click to select.
  - Defaults to show open tickets only (excludes Resolved/Closed); toggle with "Open only".
  - Queue views: `All`, `Unassigned`, `Mine`.
  - Assignee: when using the `Mine` view, select a user via a searchable combobox (type email or name) instead of pasting a GUID.
  - Filters: `Status`, `Priority`, text `Search`; changes auto-load results.
  - Pagination with `Prev`/`Next` using `page`/`pageSize` on `/api/tickets`.
  - Click a ticket to open details.

- `Ticket Detail` (`/agent/tickets/{id}?customerAccountId={accountId}`)
  - Displays ticket metadata, description, and message thread.
  - Add a new message (Public/Private); posts to `/api/tickets/{id}/messages`.
  - Message composer uses a Markdown editor (bold/italic/lists) consistent with the public ticket form; the Post Message button is enabled for quicker drafting.
  - Assign to user via a searchable combobox (type email or name); results are fetched server-side using `/api/users?q=...`.
  - Manage attachments:
    - Pick a file, preview images before upload, and upload with a progress bar.
    - Lists attachments on the ticket detail (image types render a thumbnail and link to the file URI).
    - Backed by `/api/tickets/{id}/attachments` (multipart upload + list).

- `Notifications` (`/agent/notifications`)
  - Enter a `User Id` (Guid) to list notifications via `/api/notifications`.
  - Mark individual notifications as read using `/api/notifications/{id}/read`.

> Note: Authentication/authorization wiring will come later. For now, IDs are typed into the UI to scope data (Customer Account Id; optional User Id for the `Mine` queue). This keeps the UI usable against local test data and the existing integration tests.

## Dev Notes

- Components live in `src/Server/Components/Pages/Agent/`.
- Navigation entries were added in `src/Server/Components/Layout/NavMenu.razor`.
- Ticket list API now supports `status`, `priority`, `assignee`, `unassigned`, `q` (search), `page`, and `pageSize` parameters.
- Minimal Notifications APIs were added in `src/Server/Program.cs` to support the UI and are covered by tests in `tests/Helpdesk.Tests/Api/NotificationsApiTests.cs`.

## Local Testing

1. Run the Server project: `dotnet run --project src/Server`
2. Use the existing integration tests to seed sample data or create tickets via the public API.
3. Navigate to `/agent/queue`, type to search a customer, select it, and click `Load`.

## AI Messages and Internal Notes

- AI-authored activity is clearly labeled in the ticket timeline. Messages created by an AI Agent display an “AI” badge next to the author type.
- Private/internal notes display an “Internal” badge to distinguish them from public updates. Use the “Show internal notes” toggle to include or hide them in the timeline view.
- Internally, AI-authored messages are recorded with `AuthorType = AI` and default to `Visibility = Private` when added by automated triage.

## Audit Trail for AI Actions

- When the AI triage service performs an action (e.g., add comment, assign, resolve), an audit event `ai.triage.action` is emitted including:
  - `AiUserId` (the AI agent’s user ID)
  - Ticket identifiers (`Id`, `Number`, `CustomerAccountId`)
  - Action details (`Action`, and if available, `Content`, `KbLinks`, `Reason`)
