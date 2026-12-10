#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
domain=${1:?Usage: scrape.sh domain latitude longitude radius-km}
[[ $domain =~ ^[a-z]+(-[a-z]+)*$ && -d ../business-discovery/domains/$domain ]] || exit 1
shift
[[ $# == 3 ]] || exit 1
exec 9>".scraper.lock"
flock -n 9 || { echo 'A directory scrape is already running.'; exit 1; }
mkdir -p "state/domains/$domain" state/reports
mounts=()
for folder in data exports reports; do
  mkdir -p "state/domains/$domain/$folder"
  mounts+=(-v "$PWD/state/domains/$domain/$folder:/app/domains/$domain/$folder")
done
docker compose --env-file .env -f compose.yml run --rm --no-deps "${mounts[@]}" scraper --domain "$domain" --lat "$1" --lng "$2" --radius "$3"
