"""Integration checks in a generated temporary database, never the production database."""
import datetime
import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import sys
import time
import urllib.error
import urllib.request
import uuid

os.chdir(Path(__file__).resolve().parent)
database = "aio_deploy_check_" + str(time.time_ns())
assert re.fullmatch(r"aio_deploy_check_[0-9]+", database)
settings = dict(line.split("=", 1) for line in Path(".env").read_text().splitlines() if line and not line.startswith("#") and "=" in line)
dc = ["docker", "compose", "--env-file", ".env", "-f", "compose.yml"]
api_name, agent_name, web_name = "aio-verification-api", "aio-verification-agent", "aio-verification-web"
env_path = Path("state/verification.env")
env_path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
key = secrets.token_hex(32)
password = secrets.token_urlsafe(25)
env = {
    "ASPNETCORE_ENVIRONMENT": "Production", "DbProvider": "PostgreSQL",
    "ConnectionStrings__DefaultConnection": f"Host=db;Database={database};Username=aio_app;Password={settings['APP_DB_PASSWORD']};Maximum Pool Size=10",
    "Jwt__Secret": secrets.token_hex(32), "Redis__ConnectionString": "",
    "Database__AutoMigrate": "true", "Hangfire__WorkerCount": "1",
    "LocalAgent__Enabled": "true", "LocalAgent__BaseUrl": "http://127.0.0.1:8001/",
    "LocalAgent__ApiKey": key, "LOCAL_AGENT_API_KEY": key,
    "BOOTSTRAP_ADMIN_EMAIL": "admin@deployment.invalid", "BOOTSTRAP_ADMIN_PASSWORD": password,
}

def run(command, **kwargs):
    return subprocess.run(command, check=True, stdout=subprocess.DEVNULL, **kwargs)

def sql(statement, db="postgres"):
    run(dc + ["exec", "-T", "db", "psql", "-U", "aio_admin", "-d", db, "-v", "ON_ERROR_STOP=1"], input=statement.encode())

def request(path, method="GET", body=None, token=None, expected=200):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    req = urllib.request.Request("http://127.0.0.1:5088" + path, data=None if body is None else json.dumps(body).encode(), headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=45 if "--rag" in sys.argv else 20) as response:
            status, content = response.status, response.read()
    except urllib.error.HTTPError as error:
        status, content = error.code, error.read()
    assert status == expected, f"{method} {path}: expected {expected}, got {status}"
    return json.loads(content) if content and content[:1] in (b"{", b"[") else content

release = settings.get("RELEASE", "initial")
if "--rag" in sys.argv:
    if not settings.get("GEMINI_API_KEY"):
        raise RuntimeError("Configure Gemini privately before the optional synthetic RAG test")
    env.update({"RAG_ENABLED": "true", "GEMINI_API_KEY": settings["GEMINI_API_KEY"],
        "GEMINI_MODEL": settings.get("GEMINI_MODEL", "gemini-3.5-flash-lite"), "GEMINI_DAILY_REQUEST_LIMIT": "2"})
created = False
started = []
env_created = False
ui_created = False
ui_state = Path("state/verification-ui.json")
ui_stop = Path("state/verification-ui.stop")
try:
    for name in (api_name, agent_name, web_name):
        exists = subprocess.run(["docker", "container", "inspect", name], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode == 0
        if exists:
            raise RuntimeError("A verification container already exists; investigate before rerunning.")
    if env_path.exists():
        raise RuntimeError("A verification environment already exists; investigate before rerunning.")
    fd = os.open(env_path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
    env_created = True
    with os.fdopen(fd, "w") as output:
        output.write("\n".join(f"{k}={v}" for k, v in env.items()) + "\n")
    sql(f'CREATE DATABASE "{database}" OWNER aio_app;')
    created = True
    run(["docker", "run", "--rm", "--network", "aio-finder_default", "--memory", "384m", "--env-file", str(env_path), f"aio-finder-api:{release}", "--migrate-only"])
    run(["docker", "run", "--rm", "--network", "aio-finder_default", "--memory", "384m", "--env-file", str(env_path), f"aio-finder-api:{release}", "--bootstrap-admin"])
    run(["docker", "run", "-d", "--name", api_name, "--network", "aio-finder_default", "--memory", "384m", "--env-file", str(env_path), "-p", "127.0.0.1:5088:8080", f"aio-finder-api:{release}"])
    started.append(api_name)
    run(["docker", "run", "-d", "--name", agent_name, "--network", f"container:{api_name}", "--memory", "128m", "--env-file", str(env_path), f"aio-finder-agent:{release}"])
    started.append(agent_name)
    for _ in range(45):
        try:
            request("/health/ready")
            break
        except Exception:
            time.sleep(1)
    else:
        raise RuntimeError("Isolated API did not become ready")
    owner = request("/api/auth/register", "POST", {"email": "owner@deployment.invalid", "password": password, "firstName": "Validation", "lastName": "Owner", "role": "Admin"})
    other = request("/api/auth/register", "POST", {"email": "other@deployment.invalid", "password": password, "firstName": "Validation", "lastName": "Other"})
    assert owner["role"] == other["role"] == "User"
    token = owner["accessToken"]
    identifier = str(uuid.uuid4())
    fixture = [{"Id": identifier, "GooglePlaceId": "isolated-verification", "Name": "Isolated deployment fixture", "Category": "cafe", "Latitude": 10, "Longitude": 20}]
    cache = json.dumps(fixture).replace("'", "''")
    sql(f'''INSERT INTO "Businesses" ("Id", "GooglePlaceId", "Name", "Category", "Rating", "ReviewCount", "Latitude", "Longitude", "CreatedAt") VALUES ('{identifier}', 'isolated-verification', 'Isolated deployment fixture', 'cafe', 0, 0, 10, 20, now());
INSERT INTO "ApiCaches" ("Id", "CacheKey", "ResponseJson", "ExpiresAt", "CreatedAt") VALUES ('{uuid.uuid4()}', 'nearby_search:cafe:10:20:5', '{cache}', now() + interval '1 hour', now());''', database)
    found = request("/api/search/nearby?category=cafe&latitude=10&longitude=20&radius=5", token=token)
    assert len(found) == 1 and found[0]["id"] == identifier
    lead = request("/api/lead", "POST", {"businessId": identifier}, token, 201)
    path = "/api/lead/" + lead["id"]
    for field, value in (("notes", {"notes": "Isolated verification"}), ("tags", {"tags": "verification"}), ("status", {"status": 2}), ("reminder", {"reminderDate": (datetime.datetime.now(datetime.timezone.utc) + datetime.timedelta(days=1)).isoformat()})):
        request(path + "/" + field, "PUT", value, token)
    for _ in range(40):
        details = request(path, token=token)
        if details["business"].get("websiteAnalysis") and details["business"].get("leadScore"):
            assert details["business"]["websiteAnalysis"]["pageSpeedScore"] is None
            break
        time.sleep(1)
    else:
        raise RuntimeError("Hangfire/Python audit did not persist")
    assert "passwordHash" not in json.dumps(details)
    for format in ("csv", "json", "xlsx", "pdf"):
        request("/api/lead/export?format=" + format, token=token)
    request("/api/lead/summary", token=token)
    request("/api/lead?tag=verification&status=2", token=token)
    request(path, token=other["accessToken"], expected=404)
    request(path + "/notes", "PUT", {"notes": "unauthorized"}, other["accessToken"], 404)
    request(path + "/assign", "PUT", {"assignedUserId": other["id"]}, token, 403)
    admin = request("/api/auth/login", "POST", {"email": env["BOOTSTRAP_ADMIN_EMAIL"], "password": password})
    request(path, token=admin["accessToken"])
    health = request("/api/admin/health", token=admin["accessToken"])
    assert health["localAgent"]["available"]
    # Exercise the actual HTTP pipeline, PostgreSQL JSON persistence and authorization.
    prospect_path = "/api/prospects/" + lead["id"] + "/observations"
    observation = {"service": "Website", "outcome": "NeedConfirmed", "evidence": "Synthetic owner confirmed website requirement", "sourceUrl": "https://example.com/qualification"}
    request("/api/prospects", expected=401)
    request(prospect_path, "POST", observation, other["accessToken"], 404)
    request(prospect_path, "POST", observation | {"sourceUrl": "javascript:alert(1)"}, token, 400)
    request(prospect_path, "POST", observation, token)
    scored = request("/api/prospects?service=Website&confidence=High&bestOnly=true", token=token)
    assert scored["total"] == 1 and scored["items"][0]["id"] == lead["id"]
    assert next(o for o in scored["items"][0]["opportunities"] if o["service"] == "Website")["score"] == 80
    assert request("/api/prospects", token=other["accessToken"])["total"] == 0
    request("/api/prospects/training-data", token=token, expected=403)
    training = request("/api/prospects/training-data", token=admin["accessToken"])
    assert len(training) == 1 and "evidence" not in json.dumps(training).lower()
    request(prospect_path, "POST", observation | {"outcome": "Won"}, token)
    assert request("/api/prospects?service=Website&bestOnly=true", token=token)["total"] == 0
    request(prospect_path, "POST", observation, token)
    print("PASS prospect scoring/filters, append-only evidence, won suppression, owner isolation and admin-only training data", flush=True)
    listing_id = str(uuid.uuid4())
    provider_fixture = [{"Id": listing_id, "GooglePlaceId": "osm-node-990000000002", "Name": "Synthetic discovery clinic", "Category": "clinic", "Phone": "+91 99999 12345", "Latitude": 10, "Longitude": 20}]
    encoded = json.dumps(provider_fixture).replace("'", "''")
    sql(f'''INSERT INTO "Businesses" ("Id", "GooglePlaceId", "Name", "Category", "Phone", "Rating", "ReviewCount", "Latitude", "Longitude", "CreatedAt") VALUES ('{listing_id}', 'osm-node-990000000002', 'Synthetic discovery clinic', 'clinic', '+91 99999 12345', 0, 0, 10, 20, now());
INSERT INTO "ApiCaches" ("Id", "CacheKey", "ResponseJson", "ExpiresAt", "CreatedAt") VALUES ('{uuid.uuid4()}', 'nearby_search:clinic:10:20:3', '{encoded}', now() + interval '1 hour', now());''', database)
    ranked = request("/api/search/ranked?category=clinic&latitude=10&longitude=20&radius=3&service=Website", token=token)
    assert ranked["fromCache"] and ranked["items"][0]["recommended"]["score"] == 45
    assert ranked["items"][0]["recommended"]["confidence"] == "Low"
    selection = {"businessIds": [listing_id], "service": "Website", "minimumScore": 40, "runId": ranked["runId"]}
    request("/api/search/import", "POST", selection, other["accessToken"], 400)
    imported = request("/api/search/import", "POST", selection, token)
    assert len(imported["imported"]) == 1 and not imported["outreachSent"]
    assert len(request("/api/search/import", "POST", selection, token)["imported"]) == 0
    imported_id = imported["imported"][0]["leadId"]
    imported_lead = request("/api/lead/" + imported_id, token=token)
    assert any(t["actionType"] == "DiscoveryImportedV1" and "openstreetmap.org" in t["details"] for t in imported_lead["timelines"])
    assert request("/api/workspace/activity?importsOnly=true", token=token)["total"] == 1
    assert request("/api/workspace/reports", token=token)["totalLeads"] == 2
    for endpoint in ("/api/workspace/quality", "/api/workspace/operations"):
        request(endpoint, token=token, expected=403)
        request(endpoint, token=admin["accessToken"])
    for endpoint in ("/api/search/library", "/api/workspace/accounts", "/api/workspace/accounts?view=clients", "/api/workspace/searches"):
        request(endpoint, token=token)
    assert request("/api/workspace/activity", token=other["accessToken"])["total"] == 0
    print("PASS ranked discovery, user-bound snapshots, idempotent evidence imports, workspace pages and admin-only operational views", flush=True)
    if "--rag" in sys.argv:
        request("/api/assistant/ask", "POST", {"question": "Summarize website evidence", "allowExternalProcessing": False}, token, 400)
        request("/api/assistant/ask", "POST", {"question": "Summarize website evidence", "allowExternalProcessing": True, "leadId": lead["id"]}, other["accessToken"], 404)
        status = request("/api/assistant/status", token=token)
        assert status["available"] and status["configured"] and status["enabled"]
        answer = request("/api/assistant/ask", "POST", {"question": "Summarize the saved website audit and explain what is unmeasured.", "allowExternalProcessing": True, "leadId": lead["id"]}, token)
        assert answer["mode"] == "local-bm25-gemini"
        assert answer["sources"] and all(source["id"] == lead["id"] for source in answer["sources"])
        print("PASS authorized .NET retrieval -> authenticated Python BM25 -> real Gemini -> validated source citations (synthetic evidence only)", flush=True)
    print("PASS isolated PostgreSQL registration, cached discovery, CRM writes, filtering, reminders, summary and four populated exports", flush=True)
    print("PASS durable Hangfire -> authenticated Python -> persisted audit/score; PageSpeed remains unmeasured", flush=True)
    print("PASS owner isolation, restricted reassignment and administrator access", flush=True)
    if "--ui" in sys.argv:
        if ui_state.exists() or ui_stop.exists():
            raise RuntimeError("UI verification state already exists; investigate before rerunning.")
        ui_created = True
        for index in range(13):
            business_id, lead_id = uuid.uuid4(), uuid.uuid4()
            name = f"UI test restaurant {index + 1}" if index else "A very long restaurant business name for desktop and narrow mobile qualification testing"
            sql(f'''INSERT INTO "Businesses" ("Id", "GooglePlaceId", "Name", "Category", "City", "Rating", "ReviewCount", "Latitude", "Longitude", "CreatedAt")
VALUES ('{business_id}', 'ui-{business_id}', '{name}', 'restaurant', 'Kochi', 0, 0, 10, 20, now());
INSERT INTO "Leads" ("Id", "BusinessId", "AssignedUserId", "Status", "CreatedAt", "ReminderDate")
VALUES ('{lead_id}', '{business_id}', '{owner["id"]}', 1, now(), now() - interval '1 day');''', database)
        ui_listings = []
        for index in range(14):
            business_id = str(uuid.uuid4())
            source_id = f"osm-node-990000001{index:03d}"
            name = "Synthetic discovery salon " + str(index + 1)
            sql(f'''INSERT INTO "Businesses" ("Id", "GooglePlaceId", "Name", "Category", "Phone", "City", "Rating", "ReviewCount", "Latitude", "Longitude", "CreatedAt")
VALUES ('{business_id}', '{source_id}', '{name}', 'salon', '+91 99999 12345', 'Kochi', 0, 0, 10, 20, now());''', database)
            ui_listings.append({"Id": business_id, "GooglePlaceId": source_id, "Name": name, "Category": "salon", "Phone": "+91 99999 12345", "City": "Kochi", "Latitude": 10, "Longitude": 20})
        ui_cache = json.dumps(ui_listings).replace("'", "''")
        sql(f'''INSERT INTO "ApiCaches" ("Id", "CacheKey", "ResponseJson", "ExpiresAt", "CreatedAt") VALUES ('{uuid.uuid4()}', 'nearby_search:salon:10:20:3', '{ui_cache}', now() + interval '1 hour', now());''', database)
        # Override only this disposable web container's Nginx upstream, never live Compose.
        nginx = Path("nginx.conf").read_text().replace("http://api:8080", f"http://{api_name}:8080")
        ui_config = Path("state/verification-nginx.conf").resolve()
        ui_config.write_text(nginx)
        run(["docker", "run", "-d", "--name", web_name, "--network", "aio-finder_default", "--memory", "64m",
             "-p", "127.0.0.1:5089:80", "-v", f"{ui_config}:/etc/nginx/conf.d/default.conf:ro", f"aio-finder-web:{release}"])
        started.append(web_name)
        ui_state.write_text(json.dumps({"database": database, "leadId": lead["id"], "release": release}))
        print("UI_READY: disposable web on loopback 5089. Register a test user, then assign the disposable fixture to that user. Touch state/verification-ui.stop to clean up.", flush=True)
        deadline = time.monotonic() + 7200
        while not ui_stop.exists() and time.monotonic() < deadline:
            time.sleep(1)
        if not ui_stop.exists():
            raise RuntimeError("UI verification reached its two-hour safety timeout")
except Exception:
    descriptor = os.open("state/isolated-failure.log", os.O_CREAT | os.O_TRUNC | os.O_WRONLY, 0o600)
    with os.fdopen(descriptor, "w") as output:
        subprocess.run(["docker", "logs", "--tail", "100", api_name], stdout=output, stderr=subprocess.STDOUT)
    raise
finally:
    for name in reversed(started):
        subprocess.run(["docker", "rm", "-f", name], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    if created:
        sql(f"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname='{database}';")
        sql(f'DROP DATABASE "{database}";')
    if env_created and env_path.exists():
        env_path.unlink()
    for file in (ui_state, ui_stop, Path("state/verification-nginx.conf")):
        if ui_created and file.exists():
            file.unlink()
    print("Removed isolated verification containers/database; production records were not changed", flush=True)
