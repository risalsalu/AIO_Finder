# Automatic CRM website and phone discovery

Production release `20261214-autocontact1` deployed on 14 December 2026.
Archive SHA256: `a5077ad5b2a80e4c1859590165d7454a4c04f120bd6e7fbf9662ae88e720af3e`.
Backup: `deploy/state/backups/aio-20261214T113920Z.dump` on the server.
Previous environment: `deploy/state/pre-20261214-autocontact1.env`.

CRM now provides **Check all CRM leads** without manual URL entry. A durable,
company-scoped Hangfire batch records every accessible lead and its outcome. The
agent checks existing website candidates first, then requests Google Search-grounded
website discovery through the configured Gemini service. Only cited, reachable pages
whose business name and city match are used as official website evidence. Directories
and ambiguous multi-domain matches do not establish an official website. Phone links,
matching structured data and closure notices are evidence for human review; they do
not establish ownership or WhatsApp registration. No phone or operating status is
changed during batch checking.

Phone conflicts, official matches, closure evidence and existing unresolved flags
go through the existing company-scoped review workflow. Unavailable and ambiguous
results are recorded individually in the batch. Existing confirmed closure flags and
unresolved phone conflicts are retained. Structured changes still require separate
Approve and Apply steps with freshness and CRM-fingerprint checks.

The agent accepts the existing `GEMINI_API_KEY` plus a protected JSON array in
`GEMINI_FALLBACK_API_KEYS`. Up to eight configured keys are supported. Quota/account
errors put affected keys into persistent one-hour cooldown; transient errors use a
short cooldown. A search operation attempts at most five available keys within its
time budget. The default application budget is 100 contact-search tasks/day, capped
at 200 by configuration. Keys from the same project share provider quota. Key
rotation does not add quota or override provider restrictions.

To configure fallback keys privately from PowerShell:

```powershell
pwsh -File "C:\Data Scrapper\AIO_Finder\deploy\Configure-Gemini-Fallbacks.ps1"
```

The script prompts invisibly, sends keys over pinned SSH/stdin, backs up the server
environment with restricted permissions, restarts only the agent, and queues fresh
checks for both company workspaces. Keys are not printed or saved in source. The
local setup script includes a PowerShell array-conversion compatibility correction
made after the application archive was packaged; it uploads the helper directly.

Validation: 118 backend tests, 53 Python agent tests, frontend build/lint, and isolated
PostgreSQL acceptance passed. Acceptance exercises company-scoped background batch
completion, all-lead coverage and unchanged contact fields. Before the live batch,
all 13 checked application-table fingerprints and non-release settings matched the
pre-deployment checkpoint.

The first real live batch processed all 29 Neoriz leads: 18 ProviderUnavailable,
9 NeedsIdentity, 1 KnownClosed, 1 ConflictNeedsVerification. Two review links were
queued. Emblingo has zero leads. Existing Gemini search quota is exhausted, and no
fallback keys have been provided yet. These results are not independent phone
verification. The existing Blue Moon Beach Stay exclusion remains in force and the
Grass Roots conflict remains unresolved. No phone, website or operating-status
fields changed, and no outreach was sent.

Live screenshots: `outputs/client-import-dd0b82ea/live-auto-contact.png` and
`outputs/client-import-dd0b82ea/live-auto-contact-review.png`.
Detailed batch result: `outputs/client-import-dd0b82ea/live-auto-contact-results.json`.
