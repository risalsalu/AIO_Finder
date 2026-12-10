#!/usr/bin/env bash
set -euo pipefail
psql --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" --set=ON_ERROR_STOP=1 --set=app_password="$APP_DB_PASSWORD" <<'SQL'
CREATE USER aio_app WITH PASSWORD :'app_password';
GRANT CONNECT, CREATE ON DATABASE aio_finder TO aio_app;
GRANT ALL ON SCHEMA public TO aio_app;
SQL
