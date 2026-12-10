#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
exec 9>.deploy.lock
flock -n 9 || { echo 'Another deployment is active.'; exit 1; }
[[ -f .env ]] || { echo 'Run generate-env.sh first.'; exit 1; }
dc() { docker compose --env-file .env -f "${AIO_COMPOSE_FILE:-compose.yml}" "$@"; }
dc config --quiet
dc --parallel 1 build api agent web scraper
if [[ ${1:-} == --initialize-approved ]]; then
  dc up -d --wait db
  if ! dc exec -T db sh -c 'command -v psql >/dev/null'; then
    dc exec -T db /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -i /init.sql
  fi
fi
if [[ ${1:-} == --migrate-approved || ${1:-} == --initialize-approved ]]; then
  dc up -d --wait db
  # Explicit opt-in only. Back up first for updates; initial empty database needs no backup.
  if [[ ${1:-} == --migrate-approved ]]; then bash backup.sh; fi
  dc stop agent api
  dc run --rm --no-deps api --migrate-only
fi
# Recreate all three together: agent shares the API network namespace,
# and Nginx must resolve the replacement API container address.
dc up -d --wait --force-recreate api agent web
port=$(sed -n 's/^HTTP_PORT=//p' .env)
curl --fail --silent --show-error "http://127.0.0.1:${port:-80}/health/ready"
echo 'Containers started. Complete the authenticated live acceptance checklist in DEPLOYMENT.md.'
