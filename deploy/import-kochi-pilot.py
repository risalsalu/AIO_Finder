"""Bounded, explicitly authorized Kochi pilot. Server-only credentials/evidence.

At most four provider searches and ten new leads (five per requested service).
No outreach or model generation. Re-running skips existing CRM businesses.
"""
import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import urllib.error
import urllib.parse
import urllib.request

os.chdir(Path(__file__).resolve().parent)
if "--apply" not in sys.argv:
    raise SystemExit("Run with --apply only after explicit approval of the Kochi website/WhatsApp pilot.")
settings = dict(line.split("=", 1) for line in Path(".env").read_text().splitlines() if line and not line.startswith("#") and "=" in line)
if settings.get("GOOGLE_PLACES_API_KEY"):
    raise SystemExit("This pilot is restricted to the existing public provider; review before using a billed Places key.")
dc = ["docker", "compose", "--env-file", ".env", "-f", "compose.yml"]
stamp = datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%dT%H%M%SZ")
output_path = Path(f"state/kochi-pilot-{stamp}.json")
token = None


def request(path, method="GET", body=None):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    req = urllib.request.Request("http://127.0.0.1:8088" + path, data=None if body is None else json.dumps(body).encode(), headers=headers, method=method)
    with urllib.request.urlopen(req, timeout=135) as response:
        data = response.read()
        return json.loads(data) if data else None


def database_rows(table):
    statement = f'SELECT coalesce(json_agg(t), \'[]\'::json) FROM "{table}" t;'
    return json.loads(subprocess.run(dc + ["exec", "-T", "db", "psql", "-U", "aio_admin", "-d", "aio_finder", "-tAc", statement], check=True, capture_output=True, text=True).stdout)


tables = ["Users", "Leads", "LeadTimelines", "WebsiteAnalyses", "LeadScores", "SearchHistories", "LocationHistories"]
def fingerprints(table):
    return {row.get("Id", row.get("BusinessId")): hashlib.sha256(json.dumps(row, sort_keys=True).encode()).hexdigest() for row in database_rows(table)}


before = {table: fingerprints(table) for table in tables}
businesses_before = database_rows("Businesses")
report = {"startedAt": stamp, "market": "Kochi", "center": {"latitude": 9.9816, "longitude": 76.2999}, "radiusKm": 5,
          "outreachSent": False, "modelCalls": 0, "searches": [], "imported": [], "limitations": []}
auth = request("/api/auth/login", "POST", json.loads(Path("state/admin-credentials.json").read_text()))
token = auth["accessToken"]
selected_ids = set()
try:
    for service, categories, minimum in [("Website", ["clinic", "bakery"], 40), ("WhatsAppAutomation", ["salon", "hotel"], 30)]:
        added = 0
        for category in categories:
            if added >= 5:
                break
            params = {"category": category, "latitude": 9.9816, "longitude": 76.2999, "radius": 5,
                      "service": service, "refresh": "true", "contactableOnly": "true", "minScore": minimum}
            try:
                result = request("/api/search/ranked?" + urllib.parse.urlencode(params))
            except urllib.error.HTTPError as error:
                report["limitations"].append(f"{service}/{category}: HTTP {error.code}; no substitute records invented")
                continue
            assert not result["fromCache"], "Forced refresh must not be reported as a fresh cache result"
            candidates = [r for r in result["items"] if not r["existingLeadId"] and r["business"]["id"] not in selected_ids][:5 - added]
            report["searches"].append({"service": service, "category": category, "totalMatches": result["total"], "observedAt": result["observedAt"], "runId": result["runId"]})
            if not candidates:
                continue
            selection = {"businessIds": [r["business"]["id"] for r in candidates], "service": service, "minimumScore": minimum, "runId": result["runId"]}
            imported = request("/api/search/import", "POST", selection)
            assert not imported["outreachSent"]
            for row in imported["imported"]:
                source = next(r for r in candidates if r["business"]["id"] == row["businessId"])
                details = request("/api/lead/" + row["leadId"])
                proof = next(t for t in details["timelines"] if t["actionType"] == "DiscoveryImportedV1")
                evidence = json.loads(proof["details"])
                assert evidence["SourceUrl"] == source["source"]["url"] and evidence["Service"] == service
                assert details["status"] == 1, "Discovery must not mark prospects contacted or qualified"
                report["imported"].append({**row, "name": source["business"]["name"], "confidence": source["recommended"]["confidence"],
                                           "sourceUrl": source["source"]["url"], "evidence": source["recommended"]["evidence"]})
                selected_ids.add(row["businessId"])
                added += 1
                print(f"Imported real provider candidate for {service} ({added}/5); evidence persisted", flush=True)
    for table in tables:
        after = fingerprints(table)
        assert all(after.get(identifier) == digest for identifier, digest in before[table].items()), f"Existing {table} records changed"
    after_businesses = {row["Id"]: row for row in database_rows("Businesses")}
    for old in businesses_before:
        current = after_businesses.get(old["Id"])
        assert current is not None, "Existing business removed"
        # Provider discovery may fill empty fields, but must preserve existing facts.
        assert all(current.get(key) == value for key, value in old.items() if value not in (None, "", 0)), "Existing nonempty business fields changed"
    report["existingDataPreserved"] = True
    report["completedAt"] = datetime.datetime.now(datetime.timezone.utc).isoformat()
finally:
    descriptor = os.open(output_path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
    with os.fdopen(descriptor, "w") as file:
        json.dump(report, file, indent=2)
    request("/api/auth/revoke", "POST", auth["refreshToken"])
print(f"PASS bounded Kochi pilot: {len(report['imported'])} real candidates imported; existing data preserved; no outreach or model calls")
for limitation in report["limitations"]:
    print("LIMITATION " + limitation)
print(f"Private server-side evidence report: {output_path}")
