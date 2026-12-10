"""Read-only CRM acceptance, except normal login/refresh/logout session records.

Run on the server. Baselines and credentials remain server-side. Never sends CRM
evidence to an AI provider or creates fabricated leads in the live database.
"""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import urllib.error
import urllib.request

os.chdir(Path(__file__).resolve().parent)
dc = ["docker", "compose", "--env-file", ".env", "-f", "compose.yml"]
label = next((arg.split("=", 1)[1] for arg in sys.argv if arg.startswith("--label=")), "crm1")
assert re.fullmatch(r"[a-zA-Z0-9_-]{1,50}", label)
baseline_path = Path(f"state/{label}-before.json")
tables = {name: "Id" for name in ["Users", "Businesses", "Leads", "LeadTimelines", "SearchHistories", "LocationHistories"]}
tables.update({"WebsiteAnalyses": "BusinessId", "LeadScores": "BusinessId"})


def snapshot():
    result = {}
    for table, key in tables.items():
        statement = f'''SELECT count(*) || ':' || md5(coalesce(string_agg(row_to_json(t)::text, '' ORDER BY t."{key}"), '')) FROM "{table}" t;'''
        value = subprocess.run(dc + ["exec", "-T", "db", "psql", "-U", "aio_admin", "-d", "aio_finder", "-tAc", statement], check=True, capture_output=True, text=True).stdout.strip()
        result[table] = value
    settings = dict(line.split("=", 1) for line in Path(".env").read_text().splitlines() if line and not line.startswith("#") and "=" in line)
    settings.pop("RELEASE", None)
    result["configurationHash"] = hashlib.sha256(json.dumps(settings, sort_keys=True).encode()).hexdigest()
    return result


def private_write(path, value):
    fd = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
    with os.fdopen(fd, "w") as file:
        json.dump(value, file)


if "--baseline" in sys.argv:
    private_write(baseline_path, snapshot())
    print("Saved server-side CRM row-count/content and non-release configuration fingerprints")
    sys.exit(0)

token = None


def request(path, method="GET", body=None, expected=200):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    req = urllib.request.Request("http://127.0.0.1:8088" + path, data=None if body is None else json.dumps(body).encode(), headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=35) as response:
            status, data = response.status, response.read()
    except urllib.error.HTTPError as error:
        status, data = error.code, error.read()
    assert status == expected, f"{method} {path}: expected {expected}, got {status}"
    return data


request("/health/ready")
request("/api/prospects", expected=401)
request("/api/prospects/training-data", expected=401)
credentials = json.loads(Path("state/admin-credentials.json").read_text())
auth = json.loads(request("/api/auth/login", "POST", credentials))
token = auth["accessToken"]
try:
    health = json.loads(request("/api/admin/health"))
    assert health["database"] == "Healthy" and health["localAgent"]["available"]
    services = ["Website", "WebsiteRedesign", "WhatsAppAutomation", "RestaurantPOS", "CustomSoftware", "MobileApp"]
    for service in services:
        response = json.loads(request("/api/prospects?service=" + service))
        assert response["scoringVersion"] == "rules-v2"
        for lead in response["items"]:
            assert len(lead["opportunities"]) == 6
            opportunity = next(o for o in lead["opportunities"] if o["service"] == service)
            assert 0 <= opportunity["score"] <= 100 and opportunity["evidence"]
        request("/api/prospects?service=" + service + "&bestOnly=true&confidence=High")
    request("/api/prospects?minScore=101", expected=400)
    request("/api/prospects?dueOnly=true")
    request("/api/prospects/training-data")
    request("/api/lead")
    request("/api/lead/summary")
    for path in ("/api/search/library", "/api/workspace/accounts", "/api/workspace/accounts?view=clients", "/api/workspace/activity", "/api/workspace/searches", "/api/workspace/reports", "/api/workspace/quality", "/api/workspace/operations"):
        request(path)
    for format in ("csv", "json", "xlsx", "pdf"):
        export = request("/api/lead/export?format=" + format)
        if format == "xlsx":
            assert export.startswith(b"PK")
        if format == "pdf":
            assert export.startswith(b"%PDF")
    status = json.loads(request("/api/assistant/status"))
    assert status["available"] and status["configured"] and status["enabled"]
    request("/api/assistant/ask", "POST", {"question": "Verification", "allowExternalProcessing": False}, expected=400)
    html = request("/prospects").decode()
    assets = re.findall(r'src="(/assets/[^" ]+\.js)"', html)
    assert assets and any(b"Find your next conversation" in request(asset) for asset in assets)
    print("PASS live CRM routes/assets, six service scores, filters, authorization, database/agent health and four export formats")
    print("PASS assistant configuration and consent rejection; no model generation requested")
    rotated = json.loads(request("/api/auth/refresh", "POST", {"accessToken": token, "refreshToken": auth["refreshToken"]}))
    token = rotated["accessToken"]
    request("/api/auth/revoke", "POST", rotated["refreshToken"], expected=204)
    request("/api/auth/refresh", "POST", {"accessToken": token, "refreshToken": rotated["refreshToken"]}, expected=401)
    print("PASS refresh rotation and logout revocation")
finally:
    # Revoke the initial session too if an earlier verification failed.
    request("/api/auth/revoke", "POST", auth["refreshToken"], expected=204)

before = json.loads(baseline_path.read_text())
after = snapshot()
changed = [key for key in before if before[key] != after.get(key)]
assert not changed, "Data/config fingerprints changed: " + ", ".join(changed)
private_write(Path(f"state/{label}-after.json"), after)
print("PASS all eight application-table content fingerprints/counts and non-release configuration unchanged")
print("Application counts: " + ", ".join(f"{table}={after[table].split(':')[0]}" for table in tables))
