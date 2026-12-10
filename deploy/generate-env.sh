#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
[[ ! -e .env ]] || { echo '.env exists; refusing to replace credentials.'; exit 1; }
umask 077
{
  echo 'COMPOSE_PROJECT_NAME=aio-finder'
  echo 'RELEASE=initial'
  for name in SQL_SA_PASSWORD APP_DB_PASSWORD JWT_SECRET LOCAL_AGENT_API_KEY; do
    printf '%s=Aa1%s\n' "$name" "$(openssl rand -hex 32)"
  done
  echo 'GOOGLE_PLACES_API_KEY='
  echo 'BIND_ADDRESS=0.0.0.0'
  echo 'HTTP_PORT=80'
} > .env
mkdir -p state/backups state/reports
# SQL Server container uses UID 10001. Backups are not publicly served.
chown 10001:0 state/backups
chmod 770 state/backups
echo 'Created private deploy/.env; values were not printed.'
