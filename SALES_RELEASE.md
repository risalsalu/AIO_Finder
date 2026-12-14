# Sales workspace release — deployed 14 December 2026

This report records the initial `20261214-sales1` release. The current release is `20261214-sales2`; see [SALES_ASSISTANCE_RELEASE.md](SALES_ASSISTANCE_RELEASE.md) for the daily shortlist, follow-up and proposal additions.

## Deployed changes

- Sales Desk is the default landing page for both companies, with due-follow-up and website-gap filters.
- Outreach uses deterministic saved-fact templates and the lead's stored company identity. No external AI key is needed to prepare drafts.
- Missing audits remain unknown. Category-based offers ask about fit rather than claiming confirmed needs.
- Neoriz and Emblingo have distinct SVG monograms; AIO Finder has an SVG favicon. The interface uses ivory, forest green and Inter, with a dark theme.
- Notes summaries preserve the original notes and recommend stages from completed events.
- Dashboard revenue remains unknown instead of assuming contract prices.
- The missing SQL Server company migration is included. PostgreSQL already has the equivalent migration; no new PostgreSQL migration is required for this release.
- Company CRM detail reads and writes now follow the same scope as company lead lists. A company user can work their team's leads; another company's leads remain inaccessible. Main administrators select the company they are managing.
- Existing main-administrator passwords are preserved during startup seeding.
- Reminder editors use local clock fields, and API timestamps include UTC explicitly, including SQL Server results.
- Local frontend requests use Vite's API proxy; production continues to use its own origin.

## Verification

- Frontend production build, lint and six helper tests passed.
- Python agent: 33 tests passed.
- Business discovery: 37 tests passed.
- Backend regression tests include company scope, trusted company identity, audit evidence and reminder serialization.
- The isolated SQL Server/HTTP smoke test passed login, closed public registration/recovery, cached discovery, CRM changes, Hangfire-to-Python audits, four export formats, isolation, refresh rotation and logout.
- Authenticated browser checks passed for both company accounts, outreach drafts, copying, CRM notes/stages, follow-ups, 390px mobile navigation, and light/dark themes. A reminder saved at 10:30 displayed as 10:30 after persistence.
- Browser fixtures were confined to generated temporary databases. Verification services and databases were stopped and removed afterward.

## Production status

Release **20261214-sales1** is live at https://finder.neorizsolutions.com on the existing server, 65.0.63.234. The user explicitly approved the source upload and deployment on 14 December 2026.

- Source archive SHA256: `4db9354e9f59122f286d4cb3707be7fb29bba2d890be839167c4e8cc19a60b0d`. The uploaded archive matched exactly; private credentials and database files were excluded.
- Candidate API, agent, web and scraper images built separately. Isolated PostgreSQL/HTTP acceptance passed, including both companies, spoofed-company rejection, deterministic outreach, CRM changes, Hangfire/Python auditing and all four exports. The temporary database and containers were removed.
- A production backup was restored into a separate temporary database and all eight application-table row counts matched. Restore-tested archive: `/opt/aio-finder/deploy/state/backups/aio-20261213T200604Z.dump`.
- Activation took another verified backup: `/opt/aio-finder/deploy/state/backups/aio-20261213T200636Z.dump`. No production migration was needed or run.
- API and agent health checks passed. Public HTTPS readiness and sign-in returned HTTP 200; the new title, SVG branding and frontend assets were verified.
- Authenticated live acceptance passed for both company scopes, outreach identity, unknown revenue, service filters, four exports, refresh rotation, logout, and assistant configuration/consent handling. No live CRM evidence was sent to an AI provider.
- All eight application-table content fingerprints and the non-release configuration hash matched the pre-deployment baseline: 6 users, 7,048 businesses, 22 leads, 23 lead timeline entries, 22 website analyses, 22 lead scores, 7 search histories and 15 location histories.
- The verifier's saved administrator email reference was stale. It was corrected to the existing current account name after authentication succeeded; the password and database account were unchanged.
- Previous release `20261212T143702Z`, images, source snapshot and private configuration remain available for rollback. Baseline/comparison files: `deploy/state/sales20261214-before.json` and `deploy/state/sales20261214-after.json`.
- The final live browser launch was blocked by a workstation sandbox process error (`CreateProcessWithLogonW 1920`). Earlier authenticated local desktop/mobile checks passed; deployed HTTPS, assets and authenticated APIs were verified directly. A new live visual walkthrough was not completed.

Google Places and SMTP remain optional integrations that require the owner's credentials. New live provider searches and Gemini generation were not part of this release acceptance. Sales Desk displays up to 200 recent leads. The production bundle still has a size warning; this is not a build failure.

## Repeating local verification

```powershell
npm --prefix frontend run build
npm --prefix frontend run lint
npm --prefix frontend test
npm --prefix business-discovery test
dotnet test backend/tests/LocalLeadAi.UnitTests/LocalLeadAi.UnitTests.csproj --no-restore
./local-agent/scripts/Test-Connection.ps1
# Run from local-agent for Python's package imports:
Push-Location local-agent
./.venv/Scripts/python.exe -m pytest tests -q -p no:cacheprovider
Pop-Location
```

For disposable browser checks, use `./local-agent/scripts/Test-Connection.ps1 -KeepUi`; it holds the test API at port 5088 for up to 30 minutes. Run Vite with `AIO_DEV_API_URL=http://127.0.0.1:5088` and a separate local port. The disposable-only company password is in the smoke script and must never be used for production. Create `.smoke/ui.stop` to clean up the held fixture database and processes.
