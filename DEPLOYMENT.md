# AIO Finder production deployment

## Live service

| Item | Value |
| --- | --- |
| Application | https://finder.neorizsolutions.com |
| API | https://finder.neorizsolutions.com/api |
| Readiness | https://finder.neorizsolutions.com/health/ready |
| Lightsail instance | aio-finder-prod |
| Region / zone | ap-south-1 / ap-south-1a |
| Static IP | 65.0.63.234, allocation neoriz-api-static-ip |
| Platform | Ubuntu 24.04 x86_64 |
| Plan | small_3_1: 2 GB RAM, 2 vCPUs, 60 GB SSD |
| Base price | USD 12/month before taxes, transfer overages or optional services |
| Release | 20261214-daily20 |
| Server directory | /opt/aio-finder |

The review/knowledge upgrade was deployed and verified on 2026-12-14 after approval, isolated PostgreSQL acceptance, synthetic real-Gemini checks and restore-tested backups. Five additive tables support reviews, revisions, company knowledge and manually reviewed interactions. The eight existing CRM-table fingerprints and non-release configuration remained unchanged. See [CRM_UPGRADE_RELEASE.md](CRM_UPGRADE_RELEASE.md) for usage, migration, backup, rollback and scope details. Earlier releases are documented in [SALES_ASSISTANCE_RELEASE.md](SALES_ASSISTANCE_RELEASE.md) and [SALES_RELEASE.md](SALES_RELEASE.md).

Initial deployment and recovery were verified on 2026-12-10. The user approved the smaller server and PostgreSQL. AWS rejected the $24/4 GB plan with an account plan-size restriction. SQL Server then rejected the smaller server's 1905 MiB usable physical memory. PostgreSQL is now the production database; the Windows SQL Server migration chain is maintained separately. Windows data and demo accounts were not copied into production.

The previous Neoriz instance was absent and its unattached static IP was reused. No unrelated AWS applications or domains were changed. The user added Cloudflare record `A finder -> 65.0.63.234`, DNS only. HTTPS has a valid Let's Encrypt certificate, automatic renewal and HTTP-to-HTTPS redirection. The initial certificate expires 2027-03-10; the renewal dry run passed.

## Architecture and limits

React 19/TypeScript/Vite/Tailwind static assets are served by a frontend Nginx container. Host Nginx terminates TLS and forwards to localhost:8088. The frontend proxies /api to the private .NET 8 API. Browser API requests use the same origin, avoiding production localhost URLs and broad CORS allowances.

PostgreSQL 16 stores EF Core application data and Hangfire's durable job metadata. A separate LocalLeadAi.Migrations.Postgres assembly creates the same logical tables/relationships/indexes with PostgreSQL types. The API uses the scoped aio_app role rather than the database administrator. Original SQL Server migrations remain available for Windows.

The Python 3.12 FastAPI audit service shares the API container's network namespace and binds only to 127.0.0.1:8001. Authenticated calls, public-address DNS pinning, redirect/response limits and crawler restrictions remain enabled. Website audits remain deterministic. A separate, opt-in Gemini RAG assistant provides cited answers and AI suggestions; PageSpeed remains unmeasured.

The independent 37-category Node directory pipeline is deployed as an optional scraper image. No inspected pipeline requires Chromium, Puppeteer or Playwright. Redis is optional and disabled. Use deploy/compose.yml; the older root docker-compose.yml is development infrastructure only.

Container limits: PostgreSQL 384 MiB, API 384 MiB, Python 128 MiB, frontend 64 MiB. Hangfire has one worker, PostgreSQL uses conservative connection/buffer limits, builds run sequentially, and the host has 4 GB swap. Light-idle container memory was approximately 250 MiB total, excluding the OS/host services/caches/Docker. This is not a load benchmark or high availability. Measure real usage before increasing concurrency. Do not run SQL Server on this plan.

Only TCP 80/443 are public. SSH is restricted to the operator's provisioning-time IPv4 /32. Port 8088 is loopback-only; PostgreSQL, API, agent and Docker have no published public ports. No public IPv6 address was requested. Update the Lightsail SSH allowlist if the operator's IP changes, preserving working access first.

## Private access and configuration

Production does not seed demo credentials. A random administrator login was saved privately:

- Local login: `.local-agent/deployment/production-admin.json`.
- Server login: `/opt/aio-finder/deploy/state/admin-credentials.json`, mode 600.
- Local SSH private key: `.local-agent/deployment/lightsail_rsa`.
- Pinned host key: `.local-agent/deployment/known_hosts`.
- Server environment: `/opt/aio-finder/deploy/.env`, mode 600.
- Private local environment backup: `.local-agent/deployment/production.env`.
- Private local verified database backup: `.local-agent/deployment/production-backup.dump`.

Local secret/backup files are gitignored and restricted to the operator Windows account, Administrators and SYSTEM. Their contents were not printed into chat. Keep them private and retain a protected copy. Lightsail returned no SSH host-key metadata, so the first connection used trust on first use; subsequent connections enforce the pinned key. The generated key's local ownership/passphrase quoting issue was corrected before deployment.

Independent secrets protect the database administrator, application role, JWT signing and agent service. SQL_SA_PASSWORD is a legacy variable name now used for PostgreSQL's administrative password; no SQL Server is running. Changing an environment password alone does not rotate an existing database role. Coordinate actual role changes and the API configuration.

GOOGLE_PLACES_API_KEY is blank; Google Places has not been enabled. Gemini API usage may incur charges. Gemini RAG is now configured privately on the server; setting a key in another terminal alone does not update the deployed agent. Production password recovery still requires an IPasswordResetDelivery implementation. Never print .env, use shell tracing around secrets, or publish full docker inspect/rendered Compose output. Use config --quiet. Production logging suppresses EF/HTTP-client information logs, including URLs that could contain future provider keys.

## Verification results

- Linux images built; PostgreSQL initialization and approved migrations succeeded.
- Public HTTP/frontend readiness initially returned 200. TLS hostname/certificate trust and HTTP 301 redirection passed using the known static IP without disabling certificate validation. Server-side domain HTTPS also passed.
- Admin authentication, unauthorized rejection, profile, refresh rotation and logout revocation passed.
- Authenticated CSV, JSON, XLSX and Linux-font PDF exports passed.
- Authenticated .NET-to-Python health/capability checks passed.
- Live discovery returned three real provider businesses after application filtering/deduplication. A real record was imported, notes/tags saved, and Hangfire/Python persisted the audit/score. One verification-tagged real lead remains; no fabricated fixture was inserted into production.
- A generated temporary PostgreSQL database verified registration roles, cached discovery, CRM writes/filtering/status/reminders, populated exports, owner isolation, admin access and audit persistence. Its containers/database were removed afterward.
- Integration testing found a reminder timestamp incompatibility. UTC normalization was added and the isolated checks passed afterward.
- 33 backend regression tests and 37 Node scraper tests passed. Frontend production build/lint and two HTML-safety tests passed during preparation.
- Desktop and 390 x 844 mobile sign-in layouts rendered through a temporary private SSH tunnel to the deployed frontend. Authenticated browser screens were not manually exercised; API flows were tested.
- A real PostgreSQL backup was restored into an isolated database and application row counts matched. The temporary restore database was removed.
- An actual Lightsail reboot changed the boot ID. The application recovered automatically: database/API/agent healthy, frontend running, HTTPS responding. Users, businesses, leads, audits, scores and search-history counts matched the pre-reboot checkpoint. Admin/agent access passed after reboot.
- Application startup, daily backup and Certbot renewal units/timers are enabled; certificate renewal simulation passed.

At verification, the workstation/embedded browser's upstream resolver still cached an earlier missing DNS record. Cloudflare's public resolver and the server resolved the new A record; Let's Encrypt validated it. Direct TLS tests used curl --resolve with full certificate checking. A stale DNS result is separate from certificate/server failure.

## Providers and remaining limitations

API and Node defaults are VK Maps, then Private.coffee. VK Maps returned live data from Mumbai. Private.coffee returned an internal missing-database-socket HTML error. The German endpoints were removed after checking their current commercial-application restrictions. See [OpenStreetMap's instance/policy list](https://wiki.openstreetmap.org/wiki/Overpass_API#Public_Overpass_API_instances). Search coordinates/categories are sent to the chosen provider; free public instances do not provide an availability guarantee. Total provider failures return 503 without caching invented empty results.

Known limits remain: dashboard revenue/simplified metrics retain assumptions; Google Places is unconfigured (discovery uses Overpass with free-text and `"all"` business query support); email/SMTP password recovery and external reminder notifications require SMTP credentials; PageSpeed Insights is optional (`PAGESPEED_ENABLED=true`). Historical reports may contain earlier invented values and were excluded from the release. Missing OSM ratings/reviews are not verified Google ratings. Durable queueing is not exactly-once execution per business. No sustained concurrency/load test or full authenticated browser walkthrough was performed.

## Server management

From the repository root in local PowerShell:

```powershell
ssh -i .local-agent/deployment/lightsail_rsa -o UserKnownHostsFile=.local-agent/deployment/known_hosts -o StrictHostKeyChecking=yes ubuntu@65.0.63.234
```

On AWS:

```bash
cd /opt/aio-finder/deploy
sudo systemctl status aio-finder --no-pager
sudo docker compose --env-file .env -f compose.yml ps
sudo docker compose --env-file .env -f compose.yml logs --tail=100 api agent web
sudo docker stats --no-stream
curl -f http://127.0.0.1:8088/health/ready
sudo systemctl restart aio-finder
sudo systemctl list-timers aio-backup.timer certbot.timer
```

aio-finder.service starts the stack in dependency order after Docker/network startup and waits for health. Restart policies recover exited containers. Health checks alone do not notify an operator or repair a hung process; inspect unhealthy services and journals. Docker logs rotate at 3 x 10 MB/container; Serilog retains its daily-file policy. Monitor disk/database growth. No extra paid monitoring service was created.

For an independent, bounded directory job detached from SSH:

```bash
sudo systemd-run --unit=aio-scrape-restaurants --collect /bin/bash /opt/aio-finder/deploy/scrape.sh restaurants 9.9406 76.2653 1
sudo journalctl -u aio-scrape-restaurants
```

scrape.sh prevents simultaneous CLI scrapes and persists category data/exports/reports under deploy/state/domains and consolidated output under deploy/state/reports. The legacy CLI can catch errors yet exit zero: check logs and output. No arbitrary bulk schedule was added. The existing daily CRM refresh remains in Hangfire and does not require a browser to remain open.

## Update and rollback

Existing uncommitted changes were preserved. No commit, push or PR was created. Locally, review the work and package the intended tracked/untracked source:

```powershell
./deploy/Package-Release.ps1
scp -i .local-agent/deployment/lightsail_rsa -o UserKnownHostsFile=.local-agent/deployment/known_hosts -o StrictHostKeyChecking=yes .local-agent/deployment/release.tar.gz ubuntu@65.0.63.234:/home/ubuntu/aio-release.tar.gz
```

On AWS, preserve the old source/tag, back up, extract the archive, and set a unique new RELEASE privately in deploy/.env:

```bash
cd /opt/aio-finder/deploy
sudo bash backup.sh
sudo tar -xzf /home/ubuntu/aio-release.tar.gz -C /opt/aio-finder
sudo bash deploy.sh
```

The archive excludes secrets, deployment state and generated/historical datasets. Normal deploys do not approve schema changes; startup refuses pending migrations. Review and obtain approval before `sudo bash deploy.sh --migrate-approved`. It backs up, stops the API/agent, runs a one-shot migration, then starts the stack. API/agent/frontend are recreated together because of shared networking and upstream-address caching. Expect a short interruption. Ordinary deploys must not overwrite the active Certbot-managed host Nginx configuration with the initial HTTP template.

For a code rollback without schema changes, restore prior source and RELEASE, then run `sudo docker compose --env-file .env -f compose.yml up -d --no-build --force-recreate api agent web`. Initial images and aio-finder-api:pre-reminder-20261210 were retained, along with /home/ubuntu/aio-pre-reminder-source.tar.gz. Do not prune them during the rollback window. An image rollback does not undo database migrations; obtain approval before restoring production data.

For a fresh server, setup-host.sh installs Docker/Compose, unattended upgrades and swap; generate-env.sh refuses to overwrite credentials. Set BIND_ADDRESS=127.0.0.1 and HTTP_PORT=8088 before host Nginx. compose.sqlserver.yml is reference configuration for a suitable larger server, not this machine.

## Backup and recovery

aio-backup.timer runs daily at **02:30 Asia/Kolkata**. backup.sh creates a private custom-format PostgreSQL dump and checks it using pg_restore --list. Dumps persist under deploy/state/backups. The restore drill additionally restored a dump and compared rows:

```bash
cd /opt/aio-finder/deploy
sudo bash backup.sh
sudo python3 verify-recovery.py
sudo journalctl -u aio-backup.service --no-pager
```

A verified database dump/environment was copied privately to the operator workstation. Copy fresh backups off-server regularly: same-disk dumps alone are not disaster recovery. Protect credentials/backups, establish retention and monitor disk; no automatic deletion, paid snapshots or S3 resources were enabled.

To recover, stop writers, retain the current database and obtain approval before replacing data. Restore the chosen archive into a separate database first, verify counts and app access, then perform an approved cutover. On a fresh PostgreSQL cluster, recreate/configure the scoped aio_app role and password before starting the API. Never run docker compose down -v, blindly stamp EF/Hangfire versions, or restore over Windows data.

## HTTPS and CI/CD

The active host Nginx configuration is /etc/nginx/sites-available/aio-finder. Certificate/key files remain under /etc/letsencrypt/live/finder.neorizsolutions.com/, never in source. Certbot's timer renews automatically. Test with `sudo certbot renew --dry-run --no-random-sleep-on-renew` to avoid the normal randomized delay. Validate Nginx before reload. If Cloudflare proxying is enabled later, retain origin TLS and use Full (strict), never Flexible. Change only the approved subdomain.

Active GitHub Actions workflows:

- `.github/workflows/ci.yml` runs backend unit tests, frontend lint/build/tests, and `business-discovery` tests on pushes and pull requests to `main` and `production`.
- `.github/workflows/deploy.yml` packages `HEAD` with `git archive` and deploys `production` to Lightsail (`65.0.63.234`) via pinned SSH (`PRODUCTION_HOST`, `PRODUCTION_USER`, `PRODUCTION_SSH_KEY`, `PRODUCTION_KNOWN_HOSTS`) and `/opt/aio-finder/deploy/apply-upload.sh`.
- `production` is protected to require PRs from `main` and passing CI checks before merge/deploy.

## Post-discovery updates — 2026-12-10

- Added an in-app due-reminder badge in `Navbar.tsx` polling `/api/workspace/accounts?view=followups&dueOnly=true` and linking to `/follow-ups`.
- Added `SmtpPasswordResetDelivery` for optional SMTP password-reset emails when `PasswordReset:Smtp:Host` and `PasswordReset:Smtp:From` are configured.
- Upgraded `OverpassSearchService.cs`, `Search.tsx`, and `Discovery.tsx` to support Google-style free-text keywords and `"all"` business searches.
- Renamed legacy Node XML workbook outputs in `business-discovery/` from `.xlsx` to `.xls`.
- Added optional Google PageSpeed Insights mobile score fetching in `local-agent` (`PAGESPEED_ENABLED=true`, optional `PAGESPEED_API_KEY`).

## Gemini RAG deployment update — 2026-12-10

AI Assistant is live at https://finder.neorizsolutions.com/assistant and appears in desktop/mobile navigation. It retrieves from the current user's accessible CRM leads, saved audits and notes; admins retain access to all leads. Existing audit measurements and scores remain deterministic and are not overwritten by AI.

Retrieval is local, request-scoped BM25 over bounded candidates from at most 200 recent accessible leads (or a selected lead). It uses no embedding/vector service, model download or extra paid AWS resource. At most five retrieved snippets plus the question are sent to Google, only after the UI opt-in / server-side allowExternalProcessing flag. No passwords, refresh tokens or user authentication graphs enter the knowledge payload. Citations must belong to the retrieved source set; missing evidence returns a no-evidence answer without calling Google. Generated suggestions/outreach drafts require review and are never sent automatically.

The official google-genai 3.9.0 SDK uses gemini-3.5-flash-lite with JSON-schema output. Gemini model access and real generation were verified using synthetic evidence. The isolated test covered .NET ownership filtering, the authenticated Python service, retrieval, Gemini generation and validated source citations, plus the existing CRM/audit regression flow. No production CRM notes were sent during this model test. 36 backend tests, 32 Python tests, frontend lint and frontend production build passed for this update.

The server key is private in deploy/.env. Use deploy/Configure-Gemini.ps1 from the operator's terminal to configure/rotate it; it reads an existing terminal variable or prompts invisibly and transfers it over SSH. Do not paste the key into chat. The independent LOCAL_AGENT_API_KEY still authenticates .NET-to-Python calls and is not a Google key.

Application limits: one generation at a time, 20-second Google timeout, 1600 output tokens, five assistant requests/minute/user, and 20 generation attempts per UTC day across the server. The daily counter persists in the rag-usage volume and resets at 05:30 Asia/Calcutta. Failed attempts count. Google billing/quota terms apply separately; the application limit is not a monetary cap. The Lightsail plan remains USD 12/month before tax.

No EF/database migration was required. PostgreSQL stores the existing CRM knowledge; a small SQLite file in /data stores only usage counters. Conversations and copied evidence are not persisted in an AI index. Back up the private environment after key changes and preserve the rag-usage volume during redeployments. Do not delete that volume to bypass usage limits. The previous release 20261210-prod1 and /home/ubuntu/aio-before-rag-source.tar.gz are retained for rollback.

Production password recovery delivery and reminder notification delivery remain unconfigured. The assistant currently searches saved CRM evidence; it does not ingest arbitrary PDFs/files, browse new sites or search the whole internet. Review AI responses against their excerpts, especially when notes or audit data are incomplete/stale.
Final production checks passed for assistant status, the consent requirement, the no-evidence path (without sending production notes to Google), and usage-volume write permissions. The embedded browser still encountered the existing DNS failure, so a new authenticated assistant visual walkthrough was not completed. The real Gemini end-to-end test used deployed API/agent images with an isolated database and synthetic data.

The local production.env recovery copy predates Gemini configuration. Automatic approval review blocked a refreshed export of the Gemini secret and full database to the workstation because explicit export authorization was missing. Server configuration/backups remain private; refreshed sensitive local copies require the user's explicit choice. This does not affect the running RAG service.

## Internal CRM release — 2026-12-10

Release `20261210-crm1` adds `/prospects`, six service-specific priority scores, supporting evidence/confidence, qualification questions, prospect filters and append-only sales observations. Existing lead ownership/admin access remains enforced. Observations use the existing LeadTimeline table; no EF migration or production-data conversion was run. The experimental offline trainer is not active in production; scores remain explicit rules.

The candidate was built beside production, then exercised using a generated temporary PostgreSQL database, API/agent containers and private frontend through a loopback-only SSH tunnel. Desktop 1440 × 1000, tablet 768 × 1024, mobile 390 × 844 and narrow mobile 320 × 740 were inspected. Tests covered populated/empty results, service/search/score/confidence/best/due filters, pagination, desktop/mobile observation saves, persistence after reload, unsafe-source rejection and history. Both light and dark themes were inspected. Testing exposed and fixed long-reference horizontal overflow, hidden source URLs, low-contrast validation feedback and cramped tablet filters. The final candidate frontend was rechecked before deployment. These authenticated UI writes used synthetic records only in the disposable database; the live browser check verified the deployed bundle, protected-route redirect and mobile login layout.

43 backend tests, frontend lint/build and two frontend safety tests passed. The isolated HTTP/PostgreSQL checks passed scoring, evidence persistence, won suppression, owner isolation, admin-only training-data access, CRM writes/reminders, four populated exports and deterministic audit persistence. UI test containers/database and the SSH tunnel were removed afterward.

Production switched to the exact tested images using `deploy/deploy-crm-release.sh`, without rebuilding during the switch. API, agent and web were recreated together. Server-side backups were verified before activation. The previous `20261210-rag1` images remain, with source snapshot `/home/ubuntu/aio-before-crm1-source.tar.gz` and private server rollback environment `deploy/state/pre-crm1.env`. No database volume, RAG usage volume, Certbot configuration, DNS or firewall changes were made. No refreshed sensitive local backup export occurred.

`verify-crm-live.py` passed the deployed route/assets, six service scores/filters, unauthorized rejection, administrator login, database/agent health, CSV/JSON/XLSX/PDF exports, refresh rotation/logout, assistant configuration and consent rejection. No Gemini generation was requested. HTTPS readiness and public `/prospects` returned 200 with certificate checking enabled; HTTP redirects to HTTPS. All eight checked application tables had identical before/after content fingerprints and counts, and non-release environment configuration was unchanged. Counts: 1 user, 918 businesses, 1 lead, 2 timeline entries, 1 audit, 1 score, 2 search-history rows, 1 location-history row. Normal verification authentication creates/revokes session records separately.

A fresh post-deployment backup was restored into a generated isolated database; all eight application-table counts matched, and the temporary restore database was removed. Per-release server-side fingerprints are private in `deploy/state/crm1-before.json` and `crm1-after.json`. The acceptance script uses these one-time filenames and must be adapted deliberately for later releases. Restore checking now includes LeadTimelines and LocationHistories. No reboot or sustained load benchmark was performed for this update.

## Lead discovery & Kochi pilot release — 2026-12-10

Release `20261210-discovery1` adds service-ranked provider discovery (`/discovery`), saved business library (`/directory`), user-bound 7-day snapshots, idempotent serializable CRM imports with `DiscoveryImportedV1` evidence, and expanded workspace/admin menus (`/follow-ups`, `/clients`, `/activity`, `/search-runs`, `/reports`, `/exports`, `/services`, `/team`, `/data-quality`, `/operations`). No schema migration was run; no trained model is active; no automatic outreach is sent.

Verification and deployment:

- 56 backend unit tests, frontend lint/build, and 4 frontend tests passed on the final working tree.
- Candidate containers (`20261210-discovery1`) passed isolated PostgreSQL HTTP checks and Playwright browser verification across Follow-ups (including clearing a temporary reminder), Client Accounts, Team Users, Data Quality, Jobs & Health, Admin Center, CRM audit-label/mobile checks (390px), and `/discovery` search with zero console/page/HTTP errors.
- `deploy/release-tested.sh` backed up the database (`state/backups/aio-20261210T084542Z.dump`), retained `20261210-crm1` images/source/env (`state/pre-20261210-discovery1.env`, `/home/ubuntu/aio-before-20261210-discovery1-source.tar.gz`), and recreated `api`, `agent`, and `web` together without migrations.
- `verify-crm-live.py --label=discovery1` passed all live routes/assets, six service scores, workspace/admin endpoints, exports, and session rotation/revocation with all eight pre-pilot table fingerprints unchanged (`Users=1, Businesses=1044, Leads=1, LeadTimelines=2, SearchHistories=4, LocationHistories=6, WebsiteAnalyses=1, LeadScores=1`). Public HTTPS routes returned 200.
- Bounded Kochi pilot (`deploy/import-kochi-pilot.py --apply`) imported 8 real contactable provider candidates (3 Website from `bakery`, 5 WhatsAppAutomation from `hotel`) with `DiscoveryImportedV1` evidence and `Status=New`, while preserving all existing records. `clinic` (Website) and `salon` (WhatsAppAutomation) returned HTTP 503 from the upstream provider; no substitute records were invented. Queued Hangfire/Python audits completed for all 8 new leads (`WebsiteAnalyses=9`, `LeadScores=9`).
- Post-pilot backup (`state/backups/aio-20261210T084917Z.dump`) passed isolated restore verification (`verify-recovery.py`) with matching counts: `Users=1, Businesses=1485, Leads=9, LeadTimelines=10, WebsiteAnalyses=9, LeadScores=9, SearchHistories=6, LocationHistories=6`. Temporary verification containers, databases, and SSH tunnels were removed.
- Sensitive production `.env`/Gemini key and full database backups remain server-side only (not exported to the workstation).
