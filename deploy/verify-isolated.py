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

os.chdir(os.environ.get("AIO_VERIFY_DEPLOY_DIR", Path(__file__).resolve().parent))
database = "aio_deploy_check_" + str(time.time_ns())
assert re.fullmatch(r"aio_deploy_check_[0-9]+", database)
settings = dict(line.split("=", 1) for line in Path(".env").read_text().splitlines() if line and not line.startswith("#") and "=" in line)
dc = ["docker", "compose", "--env-file", ".env", "-f", "compose.yml"]
api_name, agent_name, web_name = "aio-verification-api", "aio-verification-agent", "aio-verification-web"
env_path = Path("state/verification.env")
env_path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
key = secrets.token_hex(32)
password = "DisposableUiTest-2026!Only" if "--ui" in sys.argv else secrets.token_urlsafe(25)
env = {
    "ASPNETCORE_ENVIRONMENT": "Production", "DbProvider": "PostgreSQL",
    "ConnectionStrings__DefaultConnection": f"Host=db;Database={database};Username=aio_app;Password={settings['APP_DB_PASSWORD']};Maximum Pool Size=10",
    "Jwt__Secret": secrets.token_hex(32), "Redis__ConnectionString": "",
    "Database__AutoMigrate": "true", "Hangfire__WorkerCount": "1",
    "LocalAgent__Enabled": "true", "LocalAgent__BaseUrl": "http://127.0.0.1:8001/",
    "LocalAgent__ApiKey": key, "LOCAL_AGENT_API_KEY": key,
    "BOOTSTRAP_ADMIN_EMAIL": "admin@deployment.invalid", "BOOTSTRAP_ADMIN_PASSWORD": password,
    "CompanySeed__NeorizPassword": password, "CompanySeed__EmblingoPassword": password,
}

def run(command, **kwargs):
    return subprocess.run(command, check=True, stdout=subprocess.DEVNULL, **kwargs)

def sql(statement, db="postgres"):
    run(dc + ["exec", "-T", "db", "psql", "-U", "aio_admin", "-d", db, "-v", "ON_ERROR_STOP=1"], input=statement.encode())

def request(path, method="GET", body=None, token=None, expected=200, company=None):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    if company:
        headers["X-Company-Id"] = company
    req = urllib.request.Request("http://127.0.0.1:5088" + path, data=None if body is None else json.dumps(body).encode(), headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=45 if {"--rag", "--sales-ai"}.intersection(sys.argv) else 20) as response:
            status, content = response.status, response.read()
    except urllib.error.HTTPError as error:
        status, content = error.code, error.read()
    assert status == expected, f"{method} {path}: expected {expected}, got {status}"
    return json.loads(content) if content and content[:1] in (b"{", b"[") else content

release = os.environ.get("AIO_VERIFY_RELEASE", settings.get("RELEASE", "initial"))
assert re.fullmatch(r"[a-zA-Z0-9._-]{1,70}", release)
if {"--rag", "--sales-ai"}.intersection(sys.argv):
    if not settings.get("GEMINI_API_KEY"):
        raise RuntimeError("Configure Gemini privately before the optional synthetic RAG test")
    env.update({"RAG_ENABLED": "true", "GEMINI_API_KEY": settings["GEMINI_API_KEY"],
        "GEMINI_MODEL": settings.get("GEMINI_MODEL", "gemini-3.5-flash-lite"), "GEMINI_DAILY_REQUEST_LIMIT": "4"})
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
    # Registration is intentionally closed. Seed synthetic users only in this temporary database.
    for email, last in (("owner@deployment.invalid", "Owner"), ("other@deployment.invalid", "Other")):
        sql(f'''INSERT INTO "Users" ("Id", "Email", "PasswordHash", "FirstName", "LastName", "Role", "CreatedAt")
SELECT '{uuid.uuid4()}', '{email}', "PasswordHash", 'Validation', '{last}', 1, now() FROM "Users" WHERE "Email" = 'neon@neorizsolutions.com';''', database)
    request("/api/auth/register", "POST", {"email": "blocked@deployment.invalid", "password": password}, expected=404)
    owner = request("/api/auth/login", "POST", {"email": "owner@deployment.invalid", "password": password})
    other = request("/api/auth/login", "POST", {"email": "other@deployment.invalid", "password": password})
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
    company_leads = {}
    for company, email, display in (("neoriz", "neon@neorizsolutions.com", "Neoriz Solutions"), ("emblingo", "rishal@emblingo.com", "Emblingo Technologies")):
        account = request("/api/auth/login", "POST", {"email": email, "password": password})
        account_token = account["accessToken"]
        company_lead = request("/api/lead/manual", "POST", {"name": f"Synthetic {company} sales fixture", "category": "clinic", "city": "Kochi", "status": 1}, account_token, 201)
        company_leads[company] = (company_lead["id"], account_token)
        check_request = {"website": "https://official-contact-check.invalid/", "confirmOfficialWebsite": True}
        contact_check = request("/api/lead/" + company_lead["id"] + "/check-official-website", "POST", check_request, account_token)
        assert contact_check["result"]["state"] == "Unconfirmed" and not contact_check["crmChanged"] and not contact_check["outreachSent"]
        contact_review = request("/api/reviews/" + contact_check["reviewId"], token=account_token)
        assert contact_review["draft"]["status"] == "Pending" and contact_review["draft"]["kind"] == "data-quality"
        assert request("/api/lead/" + company_lead["id"], token=account_token)["business"]["phone"] is None
        print("PASS official-website agent failure remains unconfirmed and creates a PostgreSQL review without contact changes", flush=True)
        pitch = request("/api/assistant/lead-pitch", "POST", {"leadId": company_lead["id"], "companyName": "Untrusted agency name"}, account_token)
        assert pitch["recommendedService"] == "Website Development" and display in pitch["whatsappPitch"]
        assert "We do not have a website recorded" in pitch["whatsappPitch"]
        assert "Do you have a current website you could share?" in pitch["whatsappPitch"]
        assert "Are you currently operating" in pitch["whatsappPitch"]
        assert "Untrusted agency name" not in pitch["whatsappPitch"]
        assert request("/api/lead/summary", token=account_token)["revenue"] is None
        request("/api/lead/" + company_lead["id"] + "/notes", "PUT", {"notes": "Owner asked about enquiry handling. Requirements and commercial terms still need review."}, account_token)
        knowledge = request("/api/knowledge", "POST", {"title": "Synthetic approved service facts", "category": "services", "content": "This company offers booking enquiry software. Pricing and delivery must be reviewed per project."}, account_token)
        request("/api/workbench/generate", "POST", {"task": "knowledge", "input": "What services are approved?"}, account_token, 400)
        request("/api/knowledge/" + knowledge["id"] + "/approve", "POST", {"version": knowledge["version"]}, account_token, 403)
        approved_knowledge = request("/api/knowledge/" + knowledge["id"] + "/approve", "POST", {"version": knowledge["version"]}, admin["accessToken"], company=company)
        answer = request("/api/workbench/generate", "POST", {"task": "knowledge", "input": "What booking software is offered?"}, account_token)
        assert knowledge["id"] in answer["knowledgeIds"] and answer["mode"] == "saved-facts-checklist"
        saved = request("/api/reviews", "POST", {"kind": "message", "title": "Synthetic unsent message", "body": "Friendly review-only draft", "leadId": company_lead["id"], "knowledgeIds": answer["knowledgeIds"], "knowledgeVersions": answer["knowledgeVersions"]}, account_token)["draft"]
        unchanged = request("/api/lead/" + company_lead["id"], token=account_token)
        approved_message = request("/api/reviews/" + saved["id"] + "/approve", "POST", {"version": saved["version"]}, account_token)["draft"]
        assert unchanged == request("/api/lead/" + company_lead["id"], token=account_token)
        request("/api/reviews/" + saved["id"] + "/apply", "POST", {"version": approved_message["version"]}, account_token, 409)
        edited = request("/api/reviews/" + saved["id"], "PUT", {"version": approved_message["version"], "title": saved["title"], "body": "Edited wording needing approval again"}, account_token)
        assert edited["status"] == "Pending"
        request("/api/reviews/" + saved["id"], "PUT", {"version": 1, "title": "Old edit", "body": "Stale wording"}, account_token, 409)
        change = request("/api/reviews", "POST", {"kind": "crm-change", "title": "Synthetic proposed stage", "body": "Human review required", "leadId": company_lead["id"], "crm": {"status": 3}}, account_token)["draft"]
        request("/api/lead/" + company_lead["id"] + "/status", "PUT", {"status": 2}, account_token)
        change = request("/api/reviews/" + change["id"] + "/approve", "POST", {"version": change["version"]}, account_token)["draft"]
        request("/api/reviews/" + change["id"] + "/apply", "POST", {"version": change["version"]}, account_token, 409)
        change = request("/api/reviews/" + change["id"], "PUT", {"version": change["version"], "title": change["title"], "body": "Reviewed current CRM facts before explicit application"}, account_token)
        change = request("/api/reviews/" + change["id"] + "/approve", "POST", {"version": change["version"]}, account_token)["draft"]
        applied = request("/api/reviews/" + change["id"] + "/apply", "POST", {"version": change["version"]}, account_token)
        assert applied["draft"]["status"] == "Applied" and not applied["outreachSent"]
        request("/api/reviews/" + change["id"] + "/apply", "POST", {"version": applied["draft"]["version"]}, account_token, 409)
        assert request("/api/lead/" + company_lead["id"], token=account_token)["status"] == 3
        interaction = request("/api/reviews", "POST", {"kind": "interaction", "title": "Recorded synthetic reply", "body": "Owner requested an enquiry form discussion.", "leadId": company_lead["id"], "interaction": {"channel": "email", "direction": "inbound", "occurredAt": datetime.datetime.now(datetime.timezone.utc).isoformat()}}, account_token)["draft"]
        assert not request("/api/workbench/interactions/" + company_lead["id"], token=account_token)
        interaction = request("/api/reviews/" + interaction["id"] + "/approve", "POST", {"version": interaction["version"]}, account_token)["draft"]
        assert not request("/api/workbench/interactions/" + company_lead["id"], token=account_token)
        request("/api/reviews/" + interaction["id"] + "/apply", "POST", {"version": interaction["version"]}, account_token)
        assert len(request("/api/workbench/interactions/" + company_lead["id"], token=account_token)) == 1
        facts = request("/api/reviews", "POST", {"kind": "deal-facts", "title": "Recorded synthetic agreement", "body": "Reviewer-entered value, no estimate", "leadId": company_lead["id"], "deal": {"agreedValue": 1000, "currency": "INR"}}, account_token)["draft"]
        facts = request("/api/reviews/" + facts["id"] + "/approve", "POST", {"version": facts["version"]}, account_token)["draft"]
        request("/api/reviews/" + facts["id"] + "/apply", "POST", {"version": facts["version"]}, account_token)
        insights = request("/api/workbench/insights", token=account_token)
        assert not insights["forecasting"]["enabled"] and insights["values"][0]["recordedValue"] == 1000
        assert len(request("/api/knowledge/" + knowledge["id"] + "/history", token=account_token)) == 2
        foreign_company = "emblingo" if company == "neoriz" else "neoriz"
        request("/api/reviews/" + saved["id"], token=admin["accessToken"], expected=404, company=foreign_company)
        before_drafts = request("/api/lead/" + company_lead["id"], token=account_token)
        shortlist = request("/api/sales/shortlist", token=account_token)
        assert any(item["id"] == company_lead["id"] for item in shortlist["items"])
        assert all(item["companyName"] == display for item in shortlist["items"])
        request("/api/sales/shortlist/brief", "POST", {"allowExternalProcessing": False}, account_token, 400)
        follow = request("/api/sales/follow-up", "POST", {"leadId": company_lead["id"]}, account_token)
        assert follow["ai"] is None and display in follow["draft"]["body"]
        approved = {"leadId": company_lead["id"], "service": "WhatsApp Automation", "scope": "Reviewed enquiry form and booking notification workflow", "amount": 12345, "currency": "INR", "timeline": "After requirements review", "terms": "Payment schedule to be agreed"}
        proposal = request("/api/sales/proposal", "POST", approved, account_token)
        assert approved["scope"] in proposal["draft"]["body"] and "INR 12345" in proposal["draft"]["body"]
        assert proposal["draft"]["reviewRequired"] and not proposal["draft"]["crmChanged"] and not proposal["draft"]["outreachSent"]
        request("/api/sales/proposal", "POST", approved | {"amount": -1}, account_token, 400)
        assert before_drafts == request("/api/lead/" + company_lead["id"], token=account_token)
        if "--sales-ai" in sys.argv and company == "neoriz":
            ai_follow = request("/api/sales/follow-up", "POST", {"leadId": company_lead["id"], "allowExternalProcessing": True}, account_token)
            ai_proposal = request("/api/sales/proposal", "POST", approved | {"allowExternalProcessing": True}, account_token)
            ai_brief = request("/api/sales/shortlist/brief", "POST", {"allowExternalProcessing": True}, account_token)
            for result in (ai_follow, ai_proposal, ai_brief):
                assert result.get("ai") and result["ai"]["citations"] and result["ai"]["model"]
            kb_answer = request("/api/workbench/generate", "POST", {"task": "knowledge", "input": "Which booking software is offered?", "allowExternalProcessing": True}, account_token)
            assert kb_answer["ai"] and knowledge["id"] in kb_answer["ai"]["citations"]
            assert approved["scope"] in ai_proposal["draft"]["body"] and "INR 12345" in ai_proposal["draft"]["body"]
            assert before_drafts == request("/api/lead/" + company_lead["id"], token=account_token)
            print("PASS real Gemini shortlist briefing, personalized follow-up and proposal cover note using synthetic evidence; exact terms and CRM state preserved", flush=True)
        request("/api/auth/revoke", "POST", account["refreshToken"], account_token, 204)
    for own, foreign in (("neoriz", "emblingo"), ("emblingo", "neoriz")):
        foreign_id = company_leads[foreign][0]
        own_token = company_leads[own][1]
        request("/api/lead/" + foreign_id, token=own_token, expected=404, company=foreign)
        request("/api/assistant/lead-pitch", "POST", {"leadId": foreign_id}, own_token, 404, company=foreign)
        request("/api/sales/follow-up", "POST", {"leadId": foreign_id}, own_token, 404, company=foreign)
        request("/api/sales/proposal", "POST", {"leadId": foreign_id, "service": "Website Development", "scope": "Reviewed proposal scope"}, own_token, 404, company=foreign)
    print("PASS both company sales drafts, trusted agency identity, unknown revenue and cross-company header-spoof rejection", flush=True)
    print("PASS daily shortlist, follow-up and exact-terms proposals for both companies; generation does not change CRM or send outreach", flush=True)
    print("PASS persistent review/version history, approval without execution, explicit apply, stale CRM rejection, approved knowledge isolation, reviewed interactions and recorded deal values for both companies", flush=True)
    if "--rag" in sys.argv:
        request("/api/assistant/ask", "POST", {"question": "Summarize website evidence", "allowExternalProcessing": False}, token, 400)
        request("/api/assistant/ask", "POST", {"question": "Summarize website evidence", "allowExternalProcessing": True, "leadId": lead["id"]}, other["accessToken"], 404)
        status = request("/api/assistant/status", token=token)
        assert status["available"] and status["configured"] and status["enabled"]
        answer = request("/api/assistant/ask", "POST", {"question": "Summarize the saved website audit and explain what is unmeasured.", "allowExternalProcessing": True, "leadId": lead["id"]}, token)
        assert answer["mode"] == "local-bm25-gemini"
        assert answer["sources"] and all(source["id"] == lead["id"] for source in answer["sources"])
        print("PASS authorized .NET retrieval -> authenticated Python BM25 -> real Gemini -> validated source citations (synthetic evidence only)", flush=True)
    print("PASS isolated PostgreSQL closed registration, fixture login, cached discovery, CRM writes, filtering, reminders, summary and four populated exports", flush=True)
    print("PASS durable Hangfire -> authenticated Python -> persisted audit/score; PageSpeed remains unmeasured", flush=True)
    print("PASS owner isolation, restricted reassignment and administrator access", flush=True)
    for company,(lead_id,account_token) in company_leads.items():
        before_contacts={l['id']:(l['business'].get('phone'),l['business'].get('businessStatus'),l['business'].get('website')) for l in request('/api/lead?pageSize=1000',token=account_token)}
        batch=request('/api/contact-batches','POST',{},account_token)['run']
        for attempt in range(45):
            batch=request('/api/contact-batches',token=account_token)['run']
            if batch['status']=='Completed':break
            time.sleep(1)
        assert batch['status']=='Completed' and set(i['leadId'] for i in batch['items'])==set(before_contacts)
        assert all(i['state'] not in ('Queued','Checking','Failed') for i in batch['items'])
        after_contacts={l['id']:(l['business'].get('phone'),l['business'].get('businessStatus'),l['business'].get('website')) for l in request('/api/lead?pageSize=1000',token=account_token)}
        assert before_contacts==after_contacts
    print('PASS automatic contact batches persist, process all scoped leads and preserve contact fields; missing search access is explicit',flush=True)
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
        print("UI_READY: disposable web on loopback 5089. Sign in with the disposable company fixture accounts. Touch state/verification-ui.stop to clean up.", flush=True)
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
