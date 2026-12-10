#!/usr/bin/env bash
# Activate already-tested images without migrations, volume replacement or rebuilds.
set -euo pipefail
release=${1:?release required}
archive=${2:?source archive required}
label=${3:?verification label required}
[[ "$release" =~ ^[a-zA-Z0-9._-]{1,70}$ && "$label" =~ ^[a-zA-Z0-9_-]{1,50}$ ]] || exit 1
[[ "$archive" == /home/ubuntu/aio-*.tar.gz && -f "$archive" ]] || exit 1
cd /opt/aio-finder
exec 8>/opt/aio-release.lock
flock -n 8 || { echo 'Another release is active'; exit 1; }
exec 9>deploy/.deploy.lock
flock -n 9 || { echo 'Another deployment is active'; exit 1; }
umask 077
snapshot="/home/ubuntu/aio-before-$release-source.tar.gz"
[[ -f "deploy/state/$label-before.json" && ! -e "$snapshot" && ! -e "deploy/state/pre-$release.env" ]] || { echo 'Missing baseline or existing rollback state'; exit 1; }
for service in api agent web scraper; do docker image inspect "aio-finder-$service:$release" >/dev/null; done
cp deploy/.env "deploy/state/pre-$release.env"
sources=()
for path in backend frontend local-agent business-discovery deploy .dockerignore DEPLOYMENT.md PROSPECTS.md DISCOVERY.md; do [[ ! -e "$path" ]] || sources+=("$path"); done
tar --exclude=deploy/.env --exclude=deploy/state --exclude='*/node_modules' --exclude='*/bin' --exclude='*/obj' --exclude='*/logs' -czf "$snapshot" "${sources[@]}"
bash deploy/backup.sh
tar -xzf "$archive" -C /opt/aio-finder
cd deploy
dc() { docker compose --env-file .env -f compose.yml "$@"; }
rollback() {
    echo 'Activation failed; restoring previous environment and images'
    cp "state/pre-$release.env" .env
    dc up -d --no-build --wait --force-recreate api agent web
}
trap rollback ERR
sed -i "s/^RELEASE=.*/RELEASE=$release/" .env
dc config --quiet
dc up -d --no-build --wait --force-recreate api agent web
curl --fail --silent --show-error http://127.0.0.1:8088/health/ready
trap - ERR
echo "Activated $release. Previous configuration, images and source retained. No migration was run."
