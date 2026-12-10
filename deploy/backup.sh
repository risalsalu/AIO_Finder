#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
umask 077
dc() { docker compose --env-file .env -f "${AIO_COMPOSE_FILE:-compose.yml}" "$@"; }
stamp=$(date -u +%Y%m%dT%H%M%SZ)
if dc exec -T db sh -c 'command -v pg_dump >/dev/null'; then
  mkdir -p state/backups
  file="state/backups/aio-${stamp}.dump"
  dc exec -T db sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" --format=custom' > "$file"
  dc exec -T db pg_restore --list < "$file" > /dev/null
  echo "Verified PostgreSQL archive: $file. Copy it off-server; perform isolated restore drills."
  exit 0
fi
file="/var/opt/mssql/backup/aio-${stamp}.bak"
dc exec -T db /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -Q "BACKUP DATABASE [aio_finder] TO DISK=N'${file}' WITH COPY_ONLY, CHECKSUM; RESTORE VERIFYONLY FROM DISK=N'${file}' WITH CHECKSUM;"
echo "Verified backup: state/backups/aio-${stamp}.bak. Copy it off-server to protect against instance loss."
