# Admin Guide – AI Agents

This guide explains how administrators create and configure AI Agents, enable or disable AI features, and manage agent avatars.

AI Agents are virtual users that can assist with ticket triage and responses. They appear in the system as users with the AI role and can be enabled for automated background triage when desired.

## Prerequisites
- Set environment flags to expose the Admin → AI Agents UI and (optionally) run background triage:
  - `AI__Enabled=true` to enable AI features and show the page at `/admin/ai-agents`.
  - `AiTriage__Enabled=true` to run the background worker that reviews new, unassigned tickets.
  - Optional tuning:
    - `AiTriage__IntervalSeconds=60`
    - `AiTriage__MaxTicketsPerRun=5`
- Configure your AI provider credentials (e.g., OpenAI) via app settings or environment variables as documented in `docs/deployment.md`.

See also: `docs/deployment.md` → Global AI Feature Flag and AI Triage Worker sections.

## Create an AI Agent
1. Navigate to `/admin/ai-agents`.
2. In “New AI Agent”, enter:
   - Email: a unique email for the AI user (e.g., `ai-bot@example.com`).
   - Name: display name (e.g., `AI Tier1 Bot`).
   - Description: a short persona or specialty.
3. Click Create. The system provisions:
   - A user with the AI role.
   - An AI Agent profile record associated to the user.
4. The new agent appears in the list.

## Configure an AI Agent
1. In the AI Agents list, click Edit on an agent.
2. Update fields:
   - Name and Description
   - Provider (e.g., `OpenAI`) and Model (e.g., `gpt-4o-mini`)
3. Click Save.

Notes
- Provider/Model are stored on the agent and used by the AI services as defaults per agent.
- System prompts and advanced configuration are planned; keep descriptions concise and safe.

## Enable or Disable an Agent
- In the AI Agents list, toggle Enabled to control whether an agent can be used by background triage.
- Disabled agents remain editable, but are never selected by the triage worker.

Global AI toggle
- If `AI__Enabled=false`, the page displays a banner and AI Agents UI is disabled. Set `AI__Enabled=true` and restart the app to manage agents.

## Upload or Change an Avatar
1. Click Edit on the agent.
2. Choose an image with the file picker.
3. Click Upload Avatar.
4. The avatar preview updates when the upload completes.

Storage
- Avatars are stored using the app’s configured storage provider:
  - Local filesystem in development/test.
  - Azure Blob Storage when configured; uploaded to `avatars/agents/{userId}/...`.
  - The API returns the public or app-served URL; the UI uses this URL for display.

## Background Triage (Optional)
- When `AI__Enabled=true` and `AiTriage__Enabled=true`, a worker periodically scans new, unassigned tickets:
  - Searches the Knowledge Base for relevant articles (RAG).
  - Calls the configured AI model to decide an action:
    - Comment (usually posted as a Private internal note)
    - Assign to the AI agent
    - Resolve the ticket
    - Defer to humans (no action beyond an internal note)
- Safety defaults:
  - AI comments are Private by default to support human-in-the-loop review.
  - Confidence threshold and exchange limits prevent loops or overreach.
  - See `docs/ai-agents.md` for design details and safety options.

## Troubleshooting
- The AI Agents page is disabled: ensure `AI__Enabled=true` and restart.
- Triage is not running: set `AiTriage__Enabled=true`; check logs for `Helpdesk.Server.AI`.
- Avatars do not appear: verify storage config and that the returned URL is reachable by the app/UI.
- Provider/model errors: confirm credentials and model names match your AI provider.

