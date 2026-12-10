#!/usr/bin/env bash
# One reviewed, schema-free CRM release using the exact candidate images tested.
set -euo pipefail
cd /opt/aio-finder
exec 8>/opt/aio-release.lock
flock -n 8 || { echo 'Another release is active'; exit 1; }
exec 9>deploy/.deploy.lock
flock -n 9 || { echo 'Another deployment is active'; exit 1; }
umask 077
release=20261210-crm1
archive=/home/ubuntu/aio-crm-final.tar.gz
snapshot=/home/ubuntu/aio-before-crm1-source.tar.gz
[[ -f "$archive" && -f deploy/state/crm1-before.json && ! -e "$snapshot" && ! -e deploy/state/pre-crm1.env ]] || { echo 'Missing prerequisite or existing rollback state; investigate'; exit 1; }
for service in api agent web scraper; do docker image inspect "aio-finder-$service:$release" >/dev/null; done
dc() { docker compose --env-file .env -f compose.yml "$@"; }
old_release=$(sed -n 's/^RELEASE=//p' deploy/.env)
[[ "$old_release" =~ ^[a-zA-Z0-9._-]+$ && "$old_release" != "$release" ]] || exit 1
cp deploy/.env deploy/state/pre-crm1.env
tar --exclude=deploy/.env --exclude=deploy/state --exclude='*/node_modules' --exclude='*/bin' --exclude='*/obj' --exclude='*/logs' \
    -czf "$snapshot" backend frontend local-agent business-discovery deploy .dockerignore DEPLOYMENT.md
bash deploy/backup.sh
tar -xzf "$archive" -C /opt/aio-finder
sed -i "s/^RELEASE=.*/RELEASE=$release/" deploy/.env
cd deploy
dc config --quiet
rollback() {
    echo 'Release switch failed; restoring previous environment and images'
    cp state/pre-crm1.env .env
    dc up -d --no-build --wait --force-recreate api agent web
}
trap rollback ERR
dc up -d --no-build --wait --force-recreate api agent web
curl --fail --silent --show-error http://127.0.0.1:8088/health/ready
trap - ERR
echo "Activated $release; previous images ($old_release), private configuration and source snapshot retained. No migration was run."
