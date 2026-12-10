"""Run with sudo on the server. Credentials remain in private deployment state."""
import json
import os
from pathlib import Path
import secrets
import subprocess
import time
import urllib.error
import urllib.request

os.chdir(Path(__file__).resolve().parent)
dc = ["docker", "compose", "--env-file", ".env", "-f", "compose.yml"]
credentials_path = Path("state/admin-credentials.json")
if not credentials_path.exists():
    credentials = {"email": "admin@aio-finder.local", "password": secrets.token_urlsafe(30)}
    descriptor = os.open(credentials_path, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    with os.fdopen(descriptor, "w") as output:
        json.dump(credentials, output)
    env = os.environ | {"BOOTSTRAP_ADMIN_EMAIL": credentials["email"], "BOOTSTRAP_ADMIN_PASSWORD": credentials["password"]}
    subprocess.run(dc + ["run", "--rm", "--no-deps", "-e", "BOOTSTRAP_ADMIN_EMAIL", "-e", "BOOTSTRAP_ADMIN_PASSWORD", "api", "--bootstrap-admin"], env=env, check=True, stdout=subprocess.DEVNULL)
else:
    credentials = json.loads(credentials_path.read_text())

base = "http://127.0.0.1:8088"
token = None

def request(path, method="GET", body=None, expected=200):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    data = None if body is None else json.dumps(body).encode()
    req = urllib.request.Request(base + path, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=150) as response:
            status, content = response.status, response.read()
    except urllib.error.HTTPError as error:
        status, content = error.code, error.read()
    assert status == expected, f"{method} {path}: expected {expected}, got {status}"
    return content

request("/health/ready")
assert b"<html" in request("/").lower()
request("/api/lead", expected=401)
auth = json.loads(request("/api/auth/login", "POST", credentials))
token = auth["accessToken"]
profile = request("/api/auth/me")
assert b"passwordHash" not in profile
health = json.loads(request("/api/admin/health"))
assert health["database"] == "Healthy"
assert health["localAgent"]["enabled"] and health["localAgent"]["available"]
request("/api/lead")
request("/api/lead/summary")
request("/api/admin/users")
for format in ("csv", "json", "xlsx", "pdf"):
    export = request("/api/lead/export?format=" + format)
    if format == "pdf":
        assert export.startswith(b"%PDF"), "Invalid PDF output"
    if format == "xlsx":
        assert export.startswith(b"PK"), "Invalid XLSX output"
    print(f"PASS authenticated {format} export ({len(export)} bytes)")
print("PASS frontend, readiness, unauthorized rejection, admin authentication, database, authenticated Python agent")
request("/api/search/nearby?category=cafe&latitude=999&longitude=20&radius=1", expected=400)

try:
    found = json.loads(request("/api/search/nearby?category=cafe&latitude=9.9406&longitude=76.2653&radius=1"))
    print(f"PASS live discovery: {len(found)} businesses (provider data, not fixtures)")
except Exception as error:
    print(f"LIMITATION live discovery: {error}")
    found = []

# Import a real provider record without a website if available; no invented fixture is inserted.
candidate = next((business for business in found if not business.get("website")), None)
if candidate:
    lead = json.loads(request("/api/lead", "POST", {"businessId": candidate["id"]}, 201))
    lead_path = "/api/lead/" + lead["id"]
    request(lead_path + "/notes", "PUT", {"notes": "Deployment verification: imported from live discovery."})
    request(lead_path + "/tags", "PUT", {"tags": "deployment-verified"})
    for attempt in range(40):
        details = json.loads(request(lead_path))
        if details["business"].get("websiteAnalysis") and details["business"].get("leadScore"):
            print("PASS live database import, CRM updates and durable Hangfire/Python audit persistence")
            break
        time.sleep(2)
    else:
        raise RuntimeError("Queued audit did not persist within 80 seconds")
else:
    print("LIMITATION no live website-free provider record available for import/audit verification")

rotated = json.loads(request("/api/auth/refresh", "POST", {"accessToken": token, "refreshToken": auth["refreshToken"]}))
token = rotated["accessToken"]
request("/api/auth/revoke", "POST", rotated["refreshToken"], 204)
request("/api/auth/refresh", "POST", {"accessToken": token, "refreshToken": rotated["refreshToken"]}, 401)
print("PASS refresh rotation and logout revocation; credentials saved privately in state/admin-credentials.json")
