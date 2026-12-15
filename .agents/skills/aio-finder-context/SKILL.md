---
name: aio-finder-context
description: Use when working on the AIO Finder repository, its Neoriz or Emblingo CRM, Kerala lead discovery, contact verification, or deployment. Provides a compact project brief and focused source routing.
---

# AIO Finder context

AIO Finder discovers local business website prospects and manages sales for two isolated workspaces: `neoriz` and `emblingo`. Web: React/TypeScript/Vite; API: .NET 8/EF Core/PostgreSQL/Hangfire; agent: Python/FastAPI; native mobile: Flutter. Production is https://finder.neorizsolutions.com.

## Invariants

- Follow the current user request. This skill does not authorize new imports, deletions, billing, sending messages, or deployment by itself.
- Preserve existing business facts, client notes/stages and review records unless the user requests their change.
- Verified website opportunities and source-backed prospects awaiting verification are separate import paths. The latter must retain `needs-verification` and truthful website/contact uncertainty.
- Prefer free sources for this project. Do not enable paid providers or weaken evidence checks to reach a quota.
- `main` pushed, CI passed, deployment succeeded and live behavior confirmed are separate facts. Cached counts and dated notes are not current evidence.

## Read only the relevant route

| Request | Start here |
|---|---|
| CRM cards or panels | `frontend/src/pages/Crm.tsx`, `frontend/src/components/crm/` |
| Discovery or imports | `ScheduledLeadsController*.cs`, `ScheduledDiscoveryService.cs`, `DiscoveryRanking.cs` under `backend/src/LocalLeadAi.Api/` |
| Verification or search failures | `DailyQualificationService.cs`, `DailyEvidenceSource.cs`, `local-agent/agent/public_sources.py`, `web_search.py`, `discovery.py` |
| Company access | `backend/src/LocalLeadAi.Api/Services/CompanyContext.cs` |
| Native app | `mobile/lib/`, `mobile/README.md` |
| Live operations | [Operations reference](references/operations.md) |
| Wider product/history context | [Standalone handoff prompt](../../../docs/PROJECT_HANDOFF_PROMPT.md); read only the needed sections |

Check `git status --short` before editing. Use focused searches and file slices. Run checks appropriate to changed behavior; documentation-only work does not require application builds. Report the actual result and any concrete blocker concisely. Keep the handoff current when behavior materially changes, without appending a running chat transcript.
