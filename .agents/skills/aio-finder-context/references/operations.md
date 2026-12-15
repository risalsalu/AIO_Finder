# Operations: read when checking or changing live state

These locations were verified in December 2026. Read current configuration before using release identifiers or assuming connectivity.

## Production and access

- Web: `https://finder.neorizsolutions.com`; readiness: `/health/ready`.
- Last verified host: `ubuntu@65.0.63.234`; checkout: `/opt/aio-finder`; deployment directory: `/opt/aio-finder/deploy`.
- Production Compose: `deploy/compose.yml`. Root development Compose is not the production deployment definition.
- Host Nginx terminates TLS and proxies to loopback port `8088`. Web Nginx proxies `/api` to the API. PostgreSQL and the agent are private.
- SSH key: `.local-agent/deployment/lightsail_rsa`; pinned host identity: `.local-agent/deployment/known_hosts`.
- Server login credentials: `/opt/aio-finder/deploy/state/admin-credentials.json`. Server environment: `deploy/.env`. Read them only inside a necessary private operation; never print, commit, or place their values in command arguments, URLs, documentation or chat.

PowerShell connection from repository root:

```powershell
ssh -o ConnectTimeout=15 -i .local-agent/deployment/lightsail_rsa -o BatchMode=yes -o UserKnownHostsFile=.local-agent/deployment/known_hosts -o StrictHostKeyChecking=yes ubuntu@65.0.63.234
```

On the server, from the deployment directory:

```bash
docker compose --env-file .env -f compose.yml ps
docker compose --env-file .env -f compose.yml config --quiet
curl -fsS http://127.0.0.1:8088/health/ready
```

Use short, targeted logs. Rendered Compose, full container inspection and environment dumps can disclose secrets. SSH timeouts may require checking the server or operator IP allowlist; do not broaden firewall access automatically.

## Release discipline

1. Read `.github/workflows/deploy.yml`: currently production-branch pushes or workflow dispatch deploy; `main` pushes run CI. Recheck if the workflow changes.
2. Determine current images, live source and source changes before choosing a deployment. Preserve unrelated changes. Existing live releases have sometimes received targeted updates under the same image tag, so tags alone do not establish contents.
3. For a manual release, honor `/opt/aio-release.lock` and `deploy/.deploy.lock`. Keep a source snapshot and rollback images. Back up the database with `deploy/backup.sh` before imports or material data/configuration changes. Schema migrations are not an incidental deployment step.
4. Build only changed services. For web-only changes, restart `web` with `--no-deps`; API recreation requires checking/recreating the agent that shares its network namespace and the dependent web service.
5. Wait for healthy services, then check observable behavior. For UI changes inspect the served bundle or live UI; for imports read the Neoriz CRM API and verify counts/labels and unchanged prior records. Roll back a failed activation.

Use LF endings for uploaded Bash scripts. Do not assume temporary scripts in Windows Temp or `/home/ubuntu` still exist, are maintained, or are safe to rerun. `DEPLOYMENT.md` is useful for architecture but contains historical statements.

## Provider and data operations

- Google Places was not configured in the last checked state. Google Cloud access required MFA; the user chose a free-source approach. Key presence and billing/provider terms are mutable and need fresh checks when relevant.
- Tavily free-mode code checks Researcher plan status, no paid overage, cached account allowance, and a local monthly ceiling of 900 credits. Allowance cache: 600 seconds; failed-check cooldown: 65 seconds. The older website-search flow also has `CONTACT_SEARCH_DAILY_LIMIT`, default 100. Do not raise limits or enable a paid fallback merely to fill a lead quota.
- Public Overpass endpoints have returned timeouts and HTML errors. Provider failure is not an empty successful search and is never evidence that a website does not exist.
- Main-admin API calls targeting Neoriz need `X-Company-Id: neoriz`; Emblingo uses `emblingo`. Normal company claims govern access. Keep login/token handling server-side and revoke temporary sessions.
- Prefer application import endpoints to direct database inserts. Preserve client stages and source facts. A database read/export may help review; do not alter verification cache rows to fabricate qualification.
