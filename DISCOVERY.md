# Lead discovery and workspace administration

## Discovery workspace

Open **Service Discovery** at `/discovery` to search live providers, or **Business Library** at `/directory` to filter saved provider listings. Neither view runs a provider search automatically on page load.

- `GET /api/search/ranked` queries the configured provider (or fresh cache unless `refresh=true`), filters out demo/mock/unsupported provenance, scores each listing across all six services (`Website`, `WebsiteRedesign`, `WhatsAppAutomation`, `RestaurantPOS`, `CustomSoftware`, `MobileApp`), and stores a user-bound snapshot (`runId`) that expires after 7 days.
- Ranked searches are rate-limited to 4 requests per minute per user.
- `GET /api/search/library` searches saved provider listings with service, minimum score, contactability, and not-yet-in-CRM filters.
- `POST /api/search/import` imports up to 20 selected businesses per request in a serializable transaction, idempotently per owner/business, preserving existing businesses and non-empty fields. New leads receive discovery/service tags and an append-only `DiscoveryImportedV1` timeline record with server-generated evidence and source attribution. Audits are queued after saving; no outreach or Gemini generation is initiated.

## Scoring and limitations

- Priority scores are deterministic (`rules-v2`) indicators of potential fit, **not** purchase probabilities or confirmed buyer intent.
- Provider listings do not prove a business is currently open or wants to buy.
- Category-only signals remain **Low** confidence. Discovery imports are not positive qualification or model training labels.
- No trained model is active in production.

## Workspace & administration menus

- **Sales**: Dashboard (`/dashboard`), Best Prospects (`/prospects`), CRM Pipeline (`/crm`), Follow-ups (`/follow-ups`), Client Accounts (`/clients`).
- **Discovery**: Service Discovery (`/discovery`), Business Library (`/directory`), Map Search (`/search`), My Search Runs (`/search-runs`).
- **Insights & tools**: Account Activity (`/activity`), Sales Reports (`/reports`), Export Center (`/exports`), Service Playbook (`/services`), AI Assistant (`/assistant`).
- **Administration** (Admin-only, enforced on client and server): Team Users (`/team`), Data Quality (`/data-quality`), Jobs & Health (`/operations`), Admin Center (`/admin`).

## Bounded Kochi pilot

`deploy/import-kochi-pilot.py` implements an explicitly authorized, bounded pilot for Kochi (`9.9816, 76.2999`, 5 km radius):

- Requires `--apply` and refuses to run if `GOOGLE_PLACES_API_KEY` is configured.
- Performs at most 4 fresh provider searches (`clinic`/`bakery` for Website, `salon`/`hotel` for WhatsAppAutomation) and imports at most 10 contactable candidates (up to 5 per service).
- Verifies `DiscoveryImportedV1` evidence, `Status == New`, preservation of all existing tables/records, and writes a private server-side report under `deploy/state/`.
