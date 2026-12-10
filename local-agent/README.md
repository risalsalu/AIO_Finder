# Local Python agent

## Gemini RAG assistant

Open **AI Assistant** in the application's navigation, or `/assistant`. Choose accessible leads or one selected lead, ask a question, and explicitly opt in to sending the question/retrieved snippets to Google. AI suggestions and unsent outreach drafts are labeled separately. The assistant cannot modify records, recalculate scores, send messages, fetch arbitrary URLs or execute commands.

The backend applies lead ownership/admin rules before selecting up to 200 recent candidate records. It projects only bounded lead details, notes and saved audit facts, preselects at most 12 candidates, and stays within the agent's 16 KiB input limit. Python ranks this request-scoped knowledge using BM25 and sends at most five relevant snippets to Gemini. This is lexical RAG, not a vector/embedding index or a file-upload knowledge base. Unmatched questions do not call Google. Source IDs are validated against retrieved evidence in Python and the caller's candidate IDs in .NET. References do not guarantee every generated claim is correct; review answers and source excerpts.

The application does not retain conversations or copied CRM text in an AI index. Only daily request counters persist in the rag-usage Docker volume. Google's processing remains subject to the selected Gemini service/account terms. Never include secrets in CRM notes or questions.

The deployed default is `gemini-3.5-flash-lite` through the official `google-genai==3.9.0` SDK. Current docs were checked before implementation: [models](https://ai.google.dev/gemini-api/docs/models), [SDK JSON-schema configuration](https://github.com/googleapis/python-genai#json-response-schema). The SDK uses `response_json_schema`; the legacy OpenAPI schema field was rejected by the tested endpoint. Model access was verified and a real generation passed with synthetic evidence.

Configure production from the repository root in your own PowerShell terminal:

```powershell
pwsh -File ./deploy/Configure-Gemini.ps1
```

The script reads GEMINI_API_KEY from that terminal if present, otherwise prompts invisibly, then transfers it directly over pinned SSH into the server's private .env. It never prints the key or stores it in source. Deploy/recreate the agent after changing server environment values. For local Windows use, set GEMINI_API_KEY and RAG_ENABLED=true privately in the same terminal before starting the launcher. RAG_USAGE_PATH can override the default gitignored .local-agent/rag-usage.sqlite3 location.

| Agent setting | Default / purpose |
| --- | --- |
| RAG_ENABLED | false unless explicitly enabled |
| GEMINI_API_KEY | Private Google credential, separate from LOCAL_AGENT_API_KEY |
| GEMINI_MODEL | gemini-3.5-flash-lite |
| GEMINI_DAILY_REQUEST_LIMIT | 20 generation attempts per UTC day across the server |
| RAG_USAGE_PATH | /data/rag-usage.sqlite3 in Docker; private local path on Windows |

One generation runs at a time, with a 20-second provider timeout, a 1600-token output cap, no automatic provider retry, and five API requests/minute per authenticated user. Daily counters survive container recreation and reset by UTC date (05:30 Asia/Calcutta). Failed provider attempts count toward the application limit. This is not a monetary billing cap; Google project quotas/billing still apply. No additional AWS service or local model is required.

Protected .NET routes: GET `/api/assistant/status`, POST `/api/assistant/ask`. The latter requires allowExternalProcessing=true and optionally leadId. Service-authenticated Python routes: GET `/v1/rag/status`, POST `/v1/rag/answer`. Both retain loopback/Host/Origin protections. The old audit contract and scores stay deterministic.

Run `sudo python3 deploy/verify-isolated.py --rag` on the server from /opt/aio-finder to repeat the optional real-Gemini synthetic integration test. It uses a generated temporary database and removes its fixtures afterward; it makes a bounded Google API call. Normal non-RAG smoke tests do not send CRM data to Google.

## Website audit service

This FastAPI service runs deterministic website audits and an optional Gemini RAG assistant on loopback. The audit tool needs no LLM, AI API key, model download, shell execution or database credential. It checks HTTPS, viewport metadata, SEO metadata, declared favicon, contact/social links and technology hints. Viewport metadata is a signal, not rendered mobile testing; PageSpeed is unmeasured and returned as null. Gemini produces separately labeled answers/suggestions and never changes audit measurements or scores.

The existing application flow is unchanged: import a lead or request a re-audit, Hangfire calls `IWebsiteAnalysisService`, the .NET client authenticates to the Python agent, and .NET persists the resulting analysis and opportunity score. Daily refreshes use the same path. Scoring weights are passed from the backend's existing `ScoringWeights` configuration. No database migration is required.

## Start locally on Windows

Use PowerShell 7 with Python 3.12+, .NET 8+, Node.js, and SQL Server LocalDB available. From the repository root:

```powershell
sqllocaldb start MSSQLLocalDB
./Start-Local.ps1
```

The launcher creates `.venv` and installs locked runtime dependencies on first use. It generates a random service key in the gitignored `.local-agent/service.key`, starts the agent on `127.0.0.1:8001`, waits for readiness, and starts the existing backend on `localhost:5000` with agent mode enabled. The key is passed through child-process environment variables, not command-line arguments or logs. Stop the launcher with Ctrl+C to stop both processes.

In a second terminal:

```powershell
npm --prefix frontend run dev
```

The Admin page shows **Local Python Agent: Connected**. Importing a lead or clicking its re-audit action now queues a Python audit. Agent logs are under `.local-agent/agent.*.log`.

Custom ports or a Python installation outside PATH:

```powershell
./Start-Local.ps1 -AgentPort 8002 -ApiPort 5000 -PythonExe 'C:/path/to/python.exe'
```

To run just the agent in the foreground, use `./local-agent/Start-Agent.ps1`. Separately starting the backend with ordinary `dotnet run` leaves agent mode disabled unless the environment variables below are set. Use the combined launcher to configure both services automatically.

## Backend configuration

| Environment variable | Value |
| --- | --- |
| `LocalAgent__Enabled` | `true` |
| `LocalAgent__BaseUrl` | `http://127.0.0.1:8001/` |
| `LocalAgent__ApiKey` | Same secret as Python's `LOCAL_AGENT_API_KEY` |
| `LocalAgent__TimeoutSeconds` | `25` by default, range 1–60 |

Only loopback HTTP endpoints are accepted. The .NET client disables proxies and redirects and limits response buffering to 64 KiB. The authenticated `/api/admin/health` includes `localAgent.enabled`, `available`, and `mode`; its probe verifies the service credential and audit capability, not only an open port.

Agent mode defaults to disabled for compatibility with existing startup commands. When disabled, the existing built-in analyzer runs. When enabled, agent failures leave the last saved audit intact and fail the Hangfire job for retry; the backend never bypasses the agent's URL restrictions by silently falling back to the old crawler. A missing website is a valid audit. A timeout, unsafe URL, or unreachable website is an error and does not create a misleading deficiency score.

## Agent contract

- `GET /health`: minimal unauthenticated liveness response.
- `GET /v1/capabilities`: authenticated tools, mode, and contract version.
- `POST /v1/audits/website`: authenticated audit tool.
- Header: `Authorization: Bearer <service key>`.

Example request (the UUID is the existing business ID):

```json
{"businessId":"d9ffbe33-21dc-4c43-b9c8-1b74da9d6fb2","website":"https://example.com","phone":null,"rating":0}
```

Responses use camelCase and include the matching `businessId`, `analysis`, `leadScore`, and `mode`. The backend checks the ID, mode, score ranges, and required audit timestamps before writing results. `leadScore.scoringDetails` is a JSON object on the wire and is serialized into the existing database field by .NET.

The crawler accepts only public HTTP(S) websites on ports 80/443. Every redirect is revalidated; connections are pinned to validated public DNS addresses while preserving TLS hostname verification. It blocks localhost, LAN, metadata, link-local and reserved addresses, sends no service credential to websites, rejects non-HTML and compressed responses, and limits HTML to 2 MiB, redirects to three, requests to 16 KiB, and concurrent audits to four. DNS resolution follows the operating system's resolver timing; backend request timeouts still bound how long a job waits. Browser origins and unexpected Host headers are rejected. API docs are disabled.

## Tests

```powershell
./local-agent/.venv/Scripts/python.exe -m pip install -r local-agent/requirements-dev.lock.txt
Push-Location local-agent
./.venv/Scripts/python.exe -m pytest -q
Pop-Location
dotnet test backend/tests/LocalLeadAi.UnitTests/LocalLeadAi.UnitTests.csproj --no-restore
dotnet build backend/LocalLeadAi.slnx --no-restore
./local-agent/scripts/Test-Connection.ps1
```

The connection test starts the real agent and API, uses a separate temporary SQL database and a controlled discovery fixture, verifies Hangfire persists an actual Python audit, verifies the authenticated agent status, then checks existing CRM/security flows and exports. It stops its processes and drops only its test database. The fixture has no website, so this integration check needs no external website access; HTML parsing and crawler safety are covered by the Python tests. The existing Overpass/provider availability limitation is separate from the agent connection.

`requirements.lock.txt` records tested Windows runtime dependencies. `requirements-dev.lock.txt` also includes the test dependencies. After changing dependencies, reinstall from the appropriate lock file. Keep `.local-agent/service.key` private; delete or replace it only when rotating both services together.

Validated on 2026-12-09: 24 Python tests, 27 backend regression tests, frontend lint/build, the enabled-agent two-process smoke test, and the disabled-agent compatibility smoke test passed. Test services were stopped and their temporary databases removed afterward.

Unchanged seeded demo businesses are marked as demo data in the CRM and skipped by live audits. Their example audit values are preserved; replacing a fixture's website with a real URL makes it eligible for live auditing. See [the repair tool](../backend/tools/RepairHangfire/README.md) if an existing LocalDB installation has job tables but is missing Hangfire's version metadata.
