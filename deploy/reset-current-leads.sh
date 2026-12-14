#!/usr/bin/env bash
# Explicit user request: clear both company CRM pipelines and daily results only.
set -euo pipefail
cd /opt/aio-finder
exec 8>/opt/aio-release.lock
flock -n 8
umask 077
dc() { docker compose --env-file deploy/.env -f deploy/compose.yml "$@"; }
sql() { dc exec -T db psql -U aio_admin -d aio_finder -v ON_ERROR_STOP=1 -tAc "$1"; }
before_users=$(sql 'SELECT count(*) FROM "Users";')
before_businesses=$(sql 'SELECT count(*) FROM "Businesses";')
before_knowledge=$(sql 'SELECT count(*) FROM "CompanyKnowledge";')
echo 'Stopping CRM writes for backup and requested two-company reset'
dc stop agent api
trap 'dc up -d --no-build --wait api agent web' EXIT
bash deploy/backup.sh
backup=$(python3 -c 'from pathlib import Path; print(max(Path("deploy/state/backups").glob("aio-*.dump"), key=lambda p:p.stat().st_mtime))')
restore_db="aio_reset_restore_$(date -u +%Y%m%d%H%M%S)"
dc exec -T db createdb -U aio_admin "$restore_db"
dc exec -T db pg_restore -U aio_admin --no-owner --no-privileges -d "$restore_db" < "$backup"
expected=$(sql 'SELECT count(*) FROM "Leads";')
restored=$(dc exec -T db psql -U aio_admin -d "$restore_db" -tAc 'SELECT count(*) FROM "Leads";')
[[ "$expected" == "$restored" ]] || { echo 'Restore count mismatch; reset cancelled'; exit 1; }
dc exec -T db dropdb -U aio_admin "$restore_db"
echo "Restored backup successfully; $expected CRM leads are recoverable"
dc exec -T db psql -U aio_admin -d aio_finder -v ON_ERROR_STOP=1 <<'SQL'
BEGIN;
DO $$ BEGIN
IF EXISTS (SELECT 1 FROM "SalesInteractions" WHERE "LeadId" IN (SELECT "Id" FROM "Leads" WHERE "CompanySlug" IN ('neoriz','emblingo')))
OR EXISTS (SELECT 1 FROM "ReviewDrafts" WHERE "LeadId" IN (SELECT "Id" FROM "Leads" WHERE "CompanySlug" IN ('neoriz','emblingo')))
THEN RAISE EXCEPTION 'Reset stopped: saved review/activity references exist and must be preserved'; END IF;
END $$;
DELETE FROM "Leads" WHERE "CompanySlug" IN ('neoriz','emblingo');
DELETE FROM "ApiCaches" WHERE "CacheKey" LIKE 'scheduled-discovery:%' AND "CacheKey" <> 'scheduled-discovery:config';
UPDATE "ApiCaches" SET "ResponseJson" = ("ResponseJson"::jsonb || '{"enabled":true,"hour":9,"minute":0,"contactableOnly":true,"service":"Any"}'::jsonb)::text WHERE "CacheKey" = 'scheduled-discovery:config';
COMMIT;
SQL
[[ "$(sql 'SELECT count(*) FROM "Leads";')" == 0 ]]
[[ "$(sql 'SELECT count(*) FROM "Users";')" == "$before_users" ]]
[[ "$(sql 'SELECT count(*) FROM "Businesses";')" == "$before_businesses" ]]
[[ "$(sql 'SELECT count(*) FROM "CompanyKnowledge";')" == "$before_knowledge" ]]
echo 'Cleared both CRM pipelines and daily results; users, business catalogue and company knowledge retained.'
