#!/usr/bin/env bash
set -euo pipefail
cd /opt/aio-finder
[[ -f incoming.tar.gz && -f deploy/.env ]] || exit 1
exec 8>/opt/aio-release.lock
flock -n 8 || exit 1
stamp=$(date -u +%Y%m%dT%H%M%SZ)
mkdir -p releases
# Preserve tracked application source for a manual rollback; secrets/data stay in deploy/.
tar --exclude=./releases --exclude=./incoming.tar.gz --exclude=./deploy/state --exclude=./deploy/.env --exclude=./.git --exclude='*/node_modules' --exclude='*/bin' --exclude='*/obj' -czf "releases/source-$stamp.tar.gz" .
rm -rf frontend/src backend/src
tar -xzf incoming.tar.gz
sed -i "s/^RELEASE=.*/RELEASE=$stamp/" deploy/.env
# This path never approves or applies migrations.
bash deploy/deploy.sh
