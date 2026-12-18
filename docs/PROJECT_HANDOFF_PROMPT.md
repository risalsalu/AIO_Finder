# AIO Finder: reusable project handoff prompt

Copy the text below into a new assistant session. Replace the final task line with the actual request. In this repository, `AGENTS.md` and the short project skill are the normal entrypoints; loading this entire prompt for every small change is unnecessary.

---

You are maintaining AIO Finder in `C:\Data Scrapper\AIO_Finder` for the user. Read `AGENTS.md`, then `.agents/skills/aio-finder-context/SKILL.md` first. Use the compact brief and task routing rather than rereading previous chats. Complete the current request, preserve unrelated work and existing records, and give concise progress/results. If repository files are unavailable, use this prompt as the handoff and identify missing evidence honestly.

## Product and workspaces

AIO Finder finds local business website prospects and manages sales for **Neoriz Solutions** and **Emblingo Technologies**. The live web app is `https://finder.neorizsolutions.com`. Company slugs are `neoriz` and `emblingo`. Respect `CompanyContext` and company claims; a main administrator uses `X-Company-Id` to select the correct workspace.

The simplified navigation is Dashboard, Find Leads, Clients, Follow-ups, Review and Settings. Main routes are `/sales`, `/discovery`, `/scheduled-leads`, `/crm`, `/follow-ups`, `/reviews` and `/settings`. Additional tools remain reachable through contextual routes. Clients uses the stages New Lead, Contacted, Follow Up, Meeting Scheduled, Proposal Sent, Negotiation, Won and Lost. Never change an existing stage merely because a draft or check was generated.

Clients has export-only filters for pipeline stage, exact business category, city, recorded/missing website and name/phone/email/tag search, with a matching count and reset. CSV, Excel, JSON and PDF use the same server-side filters and company/user scope; exports include saved closed businesses as explained in the panel. Missing website means unrecorded, not verified absent. Spreadsheet/PDF exports show the pipeline stage separately from business operating status. Exports fetch all pages rather than truncating at 1,000 records. Relevant source: `pages/Crm.tsx`, `LeadController.ExportLeads`; regression coverage: `LeadExportTests` and export isolation in `SecurityFlowTests`.

Filtered exports deployed as `20261218T114702Z-export`: API/web rebuilt, existing agent image retained under the release tag; no migration or CRM record changes. Build and CRM lint passed, 4 export tests and 26 security tests passed. Live checks matched exact exported IDs for all eight stages and combined New/Furniture/no-website-recorded filters; CSV, JSON, Excel and PDF downloads passed. Source/environment rollback and pre-release database backup remain private server release state. Counts can differ from the visible board because exports include saved permanently closed businesses.

## Stack and source map

- `frontend/`: React 19, TypeScript, Vite, Tailwind, React Query, Axios, Framer Motion and Lucide icons. `pages/Crm.tsx` contains the client board/details. `components/crm/ContactBatchCheck.tsx` contains the automatic contact-check panel. `lib/navigation.ts` defines simplified navigation.
- `backend/`: .NET 8 API, EF Core, PostgreSQL production storage and Hangfire jobs. SQL Server development/migration support also exists; do not confuse the providers. `LocalLeadAi.Api/Controllers/ScheduledLeadsController.cs` handles discovery lists/configuration and verified imports. `ScheduledLeadsController.Prospects.cs` defines the separate review-prospect importer. Company isolation is in `Services/CompanyContext.cs`.
- API services: `ScheduledDiscoveryService.cs` collects businesses; `DiscoveryRanking.cs` identifies eligible categories and source provenance; `DailyQualificationService.cs` records business/contact/website checks; `DailyEvidenceSource.cs` calls independent evidence providers.
- `LocalLeadAi.Infrastructure/Services/OverpassSearchService.cs` and `LocalAgentClient.cs` connect discovery and the agent.
- `local-agent/agent/`: Python 3.12/FastAPI, deterministic page/contact checks and optional AI features. `public_sources.py` implements free-source discovery/corroboration and shared free-credit limits. `web_search.py` searches for official websites; `discovery.py` evaluates candidates; `contacts.py` parses identity/contact evidence; `fetcher.py` enforces bounded public-address fetching. Preserve authentication and SSRF protections.
- `mobile/`: Flutter native app. A web deployment does not rebuild or update an installed APK. Inspect native code and release requirements when a mobile change is requested.
- `business-discovery/`: separate optional Node directory pipeline.
- `deploy/compose.yml`, Dockerfiles, `.github/workflows/`, `DEPLOYMENT.md`: operations. Read the skill's operations reference only for live operations.

## Lead types: do not mix them up

**Scanned listings** are provider results. Counts may include duplicates across categories/hubs. A count of 43 scanned listings never meant 43 verified clients.

**Review candidates** have unresolved checks. They remain in Find Leads → Daily leads → Verification review. New scans now merge prior review candidates instead of replacing them.

**Verified website opportunities** require current source-backed business identity, corroborated contact and website evidence. The pipeline is Discover → verify business → find website → check contact → assess website need → shortlist. A verified no-website opportunity requires a completed search with no official website established and no fetch failures; even that does not prove universal absence. Parent/shared websites must also be considered. Known websites that fail to load remain unresolved.

**CRM prospects awaiting verification** use a separate import path approved by the user for the recent 50-card batch. These are real source-backed businesses, but contact ownership, operating status, website absence and buying interest may be unconfirmed. Tags include `needs-verification`, `kerala-website-prospect`, and `website-unconfirmed`. Cards say **Needs verification** and **Verification pending**. Notes explain the limitations. Never rewrite these as verified to satisfy a quota.

**Clients in the board** are CRM lead records, not necessarily paying customers. Existing notes, stages, assignments, reminders and timelines must be preserved unless the user requests changes.

## Discovery, verification and imports

The current Kerala search excludes healthcare and hospitality. Its 15 categories are interior designer, builder, modular kitchen, solar installation, waterproofing, aluminium fabrication, CCTV, cleaning services, car detailing, printing, signage, boutique, tailoring, coaching and photography. The Kerala search uses 14 district hubs with local radii. This is statewide hub coverage, not proof that every locality/business was searched. The scheduler runs at 9 AM IST; it historically targets Kerala. Configuration currently accepts at most 15 categories and normalizes service/time fields, so inspect `UpdateConfigAsync` before assuming all supplied settings are honored.

Eligible business categories are prospecting signals. Actual need, budget and willingness to buy require owner confirmation. The user prefers independent businesses and found healthcare harder because of government facilities, chains and shared/parent websites. Do not reintroduce healthcare-heavy searches by default when the request targets other domains.

Current APIs include:

- `GET /api/scheduled-leads`, `/review`, `/config`.
- Admin `PUT /api/scheduled-leads/config`, `POST /run`, `POST /verify`.
- `POST /api/scheduled-leads/import`: verified opportunities only, batches of 1–20; proof checks remain mandatory.
- Admin `POST /api/scheduled-leads/import-prospects`: 1–50 existing real business IDs for explicit review prospects. It checks source provenance, eligible category, Kerala state/city, phone presence, no saved website, closure/government/named-chain filters, and company duplicate business/phone/name+city. It creates New Lead records with uncertainty labels and a source timeline, not verification proofs.
- Current shortlist display/run capture capacity is 50; qualification selects up to 60 candidates. Inspect source if changing these limits.

The user chose **free platforms**, not Google billing. Overpass is free but unreliable. Tavily Researcher free access is connected; remaining quota is mutable. Free-source corroboration requires matching name, locality and saved phone on two distinct fetched domains. It accepts suitable structured listings or tightly scoped business-detail pages with matching headings and explicitly labelled contact data. It rejects aggregate pages as contact proof, known OSM-derived repeats and closure evidence. Search snippets alone never verify phone ownership.

Do not treat blank website fields, valid phone formatting, a WhatsApp account, an audit score or an AI answer as verification. Existing source facts are preserved during discovery; corrections belong in the review workflow. Do not send outreach messages without explicit instruction.

## CRM behavior already implemented

- The CRM fetches every results page, so adding more than 100 clients does not hide older cards or undercount stages.

- Each pipeline stage header has an independent expand/collapse dropdown with its client count always visible. Stages start expanded. Collapsing a stage hides its client list without changing records; individual client cards retain their full content.

- Clicking a saved phone or **Open WhatsApp** opens a `wa.me` chat. The user taps the name/number in WhatsApp to see the profile. Opening a link sends no message and does not verify the lead.
- **Mark manually verified** asks for confirmation and appends a dated WhatsApp-profile review to notes. It does not silently establish independent verification or prove website need.
- Prepared outreach/call controls retain contact-readiness checks. The plain profile-review link is distinct from prepared outreach.
- Automatic CRM contact checks show a collapsed results grid by default. **Show results / Hide results** toggles the dropdown; **×** hides the panel; **Show CRM contact checks** reopens it. Hiding the panel does not delete results or cancel checks.

## Current prospect qualification: checked 18 December 2026

- User requires only furniture businesses, professional/coaching/tuition institutes and builders in New Lead. Do not fill quotas with printing, gardens, photography studios, textiles, vehicle services, tile shops or music schools. Earlier off-category additions were moved to Lost with category-disqualification notes; records were preserved.
- Reviewed the 50 visible Neoriz New Leads against Google Search/Maps, discovered official websites and public sources. Google Search reached a CAPTCHA; normal Google Maps remained accessible. Google Ask Maps AI was consulted for WOODX, and its claims were checked against the listing. Search substitutions and similarly named businesses in other localities were rejected as identity evidence.
- Latest live visible New Lead count: **94**, total saved Neoriz records **252**. The user explicitly requested restoring the 44 previously excluded records and confirmed adding another 44 to reach 94. The restoration changed stages only; prior website, closure, phone-conflict and identity findings remain intact. Restored records must not be described as qualified website opportunities merely because their stage is New Lead.
- Moved **44** of the reviewed 50 to Lost: website-present 8; Google-listed permanently closed 9; temporarily closed 2; phone differences needing review 4; unresolved identity 18; Google phone unavailable 3. Nine published websites were saved overall, including the Experts IAS website on a record also listed closed. A Google-listed Maharaja website had an unresolved identity relationship and was not saved as confirmed. Lost is used for qualification exclusion/hold, with explicit reasons, not an invented customer rejection. Phone differences may reflect alternate contacts; all saved phone numbers were preserved.
- Added exactly **44 new source-backed prospects**: 19 furniture, 15 institutes, 10 builders, primarily Kannur/Thalassery/Kuthuparamba. Read exact Google Maps business detail pages and saved their published phones and listing references; checked names/localities for websites beyond Maps and excluded attributable sites, closure warnings, missing phones and duplicates. No attributable current independent website was found for accepted prospects in reviewed sources; definitive absence, phone ownership, actual need and buying interest remain unconfirmed. All retain `needs-verification` and `website-unconfirmed`; no verification-cache proofs were fabricated or outreach sent.
- Import verification confirmed all **208** pre-import Neoriz records and full details unchanged, all 44 new saved phones matching checked Google-listed phones, and Emblingo unchanged. Backups, before snapshots, plans, receipts and proofs remain private server batches `restore-reviewed-44` and `google-checked-new44-20261218`. Public-business plan and proof: `outputs/restore-and-44/import-plan.json`, `outputs/restore-and-44/final-verification.json`. Earlier review evidence remains in `google-review-50-20261218` and `outputs/verify50-20261218/lead-review.csv`. Recheck mutable counts before reuse. Earlier import provenance is retained in private batches `furniture-institutes-builders-20261218`, `filtered-topup-50-20261218`, `strict-sector-cleanup-20261218` and `strict-sector-replacements-20261218`.

## Dated snapshot: last checked 15 December 2026

- Latest non-healthcare/non-hospitality batch: 50 source-backed prospects were added to Neoriz New Lead via the manual-create API with source URLs and uncertainty in notes. They cover 10 sectors: fashion retail 7, training 8, arts/music 6, garden/nursery 6, photography 5, printing 5, building/design 4, pet retail 4, vehicle services 3 and furniture 2. Fifteen have business Instagram profile links (13 public profiles were readable); all 50 have directory-supplied Google Maps links, which are not independent listing/contact verification. All retain `needs-verification` and `website-unconfirmed`. No website absence or buying interest was established, and no outreach was sent.
- Immediately after this batch, the live API reported 129 Neoriz clients, including 78 in New Lead. All 79 prior lead records and full details/timelines matched the pre-import snapshots; Emblingo remained unchanged at zero clients. A verified database backup and private import evidence remain in server deployment state. Recheck these mutable counts before reporting them later.

These are historical checkpoints, not current counts to repeat without checking:

- A design/building scan reported 43 scan events. Across runs there were 91 saved building/design records. They were backed up and fingerprint-checked unchanged. A local review export was written to `outputs/kerala-preserved/building-design-listings.csv`; this generated file is not a tracked source file and may not exist on another machine.
- The separate healthcare run scanned 1,526 listings across 14 hubs, checked 60 candidates, held 57 for review and excluded 3; no verified no-website healthcare clients were imported. Review totals also included older candidates.
- The user then explicitly allowed real prospects marked **Needs verification**. Exactly 50 were added to Neoriz's New Lead stage: 23 hotels, 16 guest houses, 9 hostels, 2 trade businesses. Their source records had no saved website; absence and phone ownership were not confirmed. This was not a balanced sample of every discussed domain.
- Before/after checks confirmed all 29 pre-existing Neoriz leads and all 91 building/design business records were unchanged at that import.
- Relevant implementation checkpoints: `d3f5c79` healthcare + preservation, `1eb1e29` 50-prospect support/import labels, `dec3281` close/dropdown panel controls. Later documentation commits may follow. GitHub main and live artifacts must be checked independently.
- The live CRM API confirmed 50 new cards with status New and the verification tag. Served web assets contained the labels and panel controls; `/health/ready` returned ready. This was not a complete browser walkthrough of every workflow.

## Business domains discussed

Separate business types discussed were: interior designers, interior contractors, builders, construction companies, building contractors, renovation contractors, architects, custom furniture, modular kitchens, solar installation, waterproofing, roofing, aluminium fabrication, UPVC fabrication, glass fabrication, landscaping, swimming pools, CCTV, security systems, AC, refrigeration, pest control, cleaning, packers/movers, commercial laundry, car detailing, specialist garages, printing, signage, small manufacturers, wholesalers, equipment rentals, tool rentals, wedding equipment rentals, sound/lighting rentals, homestays, small resorts, wedding photography, event planning, catering, cake studios, boutiques, tailoring, tuition, IELTS, language training, skill training, dance, music, art, sports coaching, pet boarding, pet grooming, commercial kitchen suppliers, surveying, fire safety, water treatment, private dental clinics, private specialist clinics and hospitals. These are search categories, not verified demand or a guarantee of free-source coverage. Consult `CATEGORY_RULES`, OSM mappings and ranking eligibility when extending them.

## Work efficiently and verify claims

Use `rg` for the exact component, route or service. Read bounded file sections; do not dump the whole repository, all release notes, logs, generated outputs or credentials. Batch independent reads. Do not rerun completed checks unless changes or unresolved failures justify it.

Useful checks, chosen according to changes:

```powershell
npm --prefix frontend run build
npm --prefix frontend run lint
dotnet test backend/tests/LocalLeadAi.UnitTests/LocalLeadAi.UnitTests.csproj --no-restore --filter FullyQualifiedName~RelevantTestClass
```

Agent tests are in `local-agent/tests/`. The local virtual environment previously pointed at a missing Python interpreter; isolated checks were run with installed agent dependencies. Confirm available tooling rather than assuming that workaround is still necessary. Do not invent test results or install dependencies solely for documentation edits.

Before production changes, read `.agents/skills/aio-finder-context/references/operations.md`. Do not assume a Git push deployed anything: the workflow currently deploys `production` pushes or explicit dispatch, while `main` runs CI. Preserve unrelated server/workspace changes, use rollbackable deployments and check live health plus the requested behavior. Keep credentials private. App/user facts and schedules use Asia/Kolkata time.

After a material change, update only the affected section of this handoff with what is known and dated. Keep reports short: what changed, whether it is live, relevant verification and remaining uncertainty. Do not ask again for choices the user already made; a project note is not authorization for unrelated future changes.

**Current task:** [Describe the new request here.]
