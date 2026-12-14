"""Restore the latest backup into a generated isolated database and compare row counts."""
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import urllib.request

os.chdir(Path(__file__).resolve().parent)
dc = ["docker", "compose", "--env-file", ".env", "-f", "compose.yml"]
database = "aio_restore_check_" + str(time.time_ns())
assert re.fullmatch(r"aio_restore_check_[0-9]+", database)
tables = ("Users", "Businesses", "Leads", "LeadTimelines", "WebsiteAnalyses", "LeadScores", "SearchHistories", "LocationHistories", "CompanyKnowledge", "KnowledgeRevisions", "ReviewDrafts", "ReviewRevisions", "SalesInteractions")

def sql(statement, db="postgres"):
    return subprocess.run(dc + ["exec", "-T", "db", "psql", "-U", "aio_admin", "-d", db, "-v", "ON_ERROR_STOP=1", "-At"], input=statement.encode(), stdout=subprocess.PIPE, check=True).stdout.decode().strip()

def counts(db):
    return {table: int(sql(f'SELECT count(*) FROM "{table}";', db)) for table in tables}

before = counts("aio_finder")
if "--check-reboot" in sys.argv:
    expected = json.loads(Path("state/recovery-checkpoint.json").read_text())["rowCounts"]
    assert before == expected, "Application row counts changed across reboot"
    credentials = json.loads(Path("state/admin-credentials.json").read_text())
    req = urllib.request.Request("http://127.0.0.1:8088/api/auth/login", data=json.dumps(credentials).encode(), headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=20) as response:
        auth = json.load(response)
    req = urllib.request.Request("http://127.0.0.1:8088/api/admin/health", headers={"Authorization": "Bearer " + auth["accessToken"]})
    with urllib.request.urlopen(req, timeout=20) as response:
        health = json.load(response)
    assert health["database"] == "Healthy" and health["localAgent"]["available"]
    req = urllib.request.Request("http://127.0.0.1:8088/api/auth/revoke", data=json.dumps(auth["refreshToken"]).encode(), headers={"Content-Type": "application/json", "Authorization": "Bearer " + auth["accessToken"]})
    with urllib.request.urlopen(req, timeout=20) as response:
        assert response.status == 204
    print("PASS post-reboot persisted users, businesses, leads, audits, scores and search history; authenticated agent remains available")
    sys.exit(0)
subprocess.run(["bash", "backup.sh"], check=True)
backup = sorted(Path("state/backups").glob("aio-*.dump"))[-1]
created = False
try:
    sql(f'CREATE DATABASE "{database}";')
    created = True
    with backup.open("rb") as source:
        subprocess.run(dc + ["exec", "-T", "db", "pg_restore", "-U", "aio_admin", "--no-owner", "--no-acl", "--exit-on-error", "-d", database], stdin=source, check=True)
    assert counts(database) == before, "Restored row counts differ"
    Path("state/recovery-checkpoint.json").write_text(json.dumps({"backup": str(backup), "rowCounts": before}, indent=2))
    print("PASS isolated PostgreSQL backup restore; application table row counts match", flush=True)
    print(json.dumps(before), flush=True)
finally:
    if created:
        sql(f'DROP DATABASE "{database}";')
