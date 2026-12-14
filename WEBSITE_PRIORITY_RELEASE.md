# Daily website priority

Daily discovery searches clinics, dentists, builders, architects, interior designers,
hotels, resorts, homestays, coaching, wedding services, event management, home
services, manufacturers and wholesalers. The existing 09:00 IST schedule, Kerala
region, minimum score and twenty-result maximum remain.

Daily collection, display and import apply the same category qualification. A
business must have a supported provider reference, a public phone/email, a city,
and either no recorded website or a website audit within thirty days showing the
existing HTTPS/SEO gap criteria. Permanently closed and demo records are excluded.
There is no requirement to fill twenty slots with weaker or unrelated businesses.

Category fit uses category/subcategory fields rather than business-name keywords.
Results explain the relevant website use (appointments, portfolio, bookings,
admissions, service enquiries or product quotations). Fit does not increase the
existing evidence score or turn an unconfirmed need into confirmed demand.

Provider searches include dedicated office/craft/industrial tags for the new
sectors, and retain those categories when parsing listings.

Validation: all 147 backend unit tests passed, including priority categories,
exclusions, provider category parsing, contact and audit requirements, daily batch
limits, list/import consistency and existing security flows.

Deployment uses the current live backend source with only five reviewed files
overlaid, a database backup and rollback image. No schema or mobile app change.

Live verification on 14 December 2026: API, agent and web healthy; both Emblingo
and Neoriz return eleven qualifying current results with category-fit evidence.
The next scheduled run is 15 December 2026 at 09:00 IST. The fourteen priority
search categories are saved in the live configuration. Existing CRM records were
not removed. Release image: aio-finder-api:website-priority-1797260956026942746.
