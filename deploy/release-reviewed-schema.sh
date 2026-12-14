#!/usr/bin/env bash
# Activate an isolated-tested review/knowledge release with additive migrations.
set -euo pipefail
release=${1:?release required}
archive=${2:?archive required}
label=${3:?baseline label required}
[[ "$release" =~ ^[a-zA-Z0-9._-]{1,70}$ && "$label" =~ ^[a-zA-Z0-9_-]{1,50}$ ]] || exit 1
[[ "$archive" == /home/ubuntu/aio-*.tar.gz && -f "$archive" ]] || exit 1
[[ "$(cat "/home/ubuntu/aio-candidate-$release/candidate-verified.txt")" == "$release" ]] || { echo 'Candidate has not passed isolated checks'; exit 1; }
cd /opt/aio-finder
exec 8>/opt/aio-release.lock
flock -n 8 || exit 1
exec 9>deploy/.deploy.lock
flock -n 9 || exit 1
umask 077
snapshot="/home/ubuntu/aio-before-$release-source.tar.gz"
[[ -f "deploy/state/$label-before.json" && ! -e "$snapshot" && ! -e "deploy/state/pre-$release.env" ]] || { echo 'Missing baseline or existing rollback state'; exit 1; }
for service in api agent web scraper; do docker image inspect "aio-finder-$service:$release" >/dev/null; done
cp deploy/.env "deploy/state/pre-$release.env"
tar --exclude=deploy/.env --exclude=deploy/state --exclude='*/node_modules' --exclude='*/bin' --exclude='*/obj' --exclude='*/logs' -czf "$snapshot" backend frontend local-agent business-discovery deploy .dockerignore DEPLOYMENT.md
bash deploy/backup.sh
tar -xzf "$archive" -C /opt/aio-finder
cd deploy
dc() { docker compose --env-file .env -f compose.yml "$@"; }
rollback() {
    echo 'Activation failed; restoring previous images and configuration. Additive tables are retained.'
    cp "state/pre-$release.env" .env
    dc up -d --no-build --wait --force-recreate api agent web
}
trap rollback ERR
sed -i "s/^RELEASE=.*/RELEASE=$release/" .env
dc config --quiet
dc stop agent api
# The reviewed migration only creates five new tables, indexes and foreign keys.
dc run --rm --no-deps api --migrate-only
dc up -d --no-build --wait --force-recreate api agent web
curl --fail --silent --show-error http://127.0.0.1:8088/health/ready
trap - ERR
echo "Activated $release with the additive review/knowledge migration; prior images, source and backup retained."
