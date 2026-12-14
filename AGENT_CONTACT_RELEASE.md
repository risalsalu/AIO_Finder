# Official website contact checks

The existing Python/RAG agent now exposes a service-authenticated
`POST /v1/contacts/check` evidence tool. It uses the existing public-address-only,
DNS-pinned fetcher and does not ask Gemini to invent or confirm contact facts.
The website tool needs neither a Google Places key nor a new model API key.

In CRM, open a lead using **Agent website check**, enter its official website,
confirm that it belongs to the business, then choose **Check website & send for
review**. A business city is required for the identity check. No website is guessed
from an ambiguous business name. The tool reads the home page and up to two
same-site contact/about pages. It extracts telephone links and matching structured
business data, matches name/city, and flags permanent-closure wording as evidence.
Unreachable websites remain unconfirmed; failures never imply closure.

The backend queues evidence in the company-scoped review queue. A single alternative
phone, a matching phone, or a closure notice can produce a structured `contact-change`
draft. Ambiguous or unavailable evidence produces an informational `data-quality`
draft. Original CRM contacts and operating status are retained during checking.
Existing unresolved conflicts are retained after inconclusive checks.

Structured contact changes require separate approval and Apply actions. Application
rejects changed CRM fingerprints and evidence older than 24 hours. Editing prose
cannot refresh stale contact evidence. Applying a closure excludes the listing using
the existing closed-business filters. Applying a reviewed website phone match records
a `WebsiteMatched` verification result and a timeline entry. A website listing match
does not establish ownership, current operation, or WhatsApp registration.

No agent route sends outreach or follows instructions embedded in fetched pages.
Website text is escaped in the UI and presented as review evidence. The application
does not provide this tool with CRM notes, commercial terms or private conversations.

Validation: 117 backend tests and 47 Python agent tests; frontend build and lint.
PostgreSQL acceptance now exercises the website-agent-to-review path for both company
scopes, including unreachable-site evidence, pending status and unchanged phones.
No database migration is required. Deployment retains the normal database backup,
previous images, environment and source archive for rollback.

Production release: `20261214-agentcontact4`, activated 14 December 2026.
Source archive SHA256: `1cb26fbb358fbaf0c86a443591fd1fe4033058f21d856f2eb618645bcf2de752`.
Backup: `deploy/state/backups/aio-20261214T112157Z.dump` on the server.
Previous environment: `deploy/state/pre-20261214-agentcontact4.env`.

A real live website check for Marari God's Own Villa returned Unconfirmed because
`https://mararigodsownvilla.in/` could not be fetched. It created pending data-quality
review `25da38dc-431e-491d-9abd-8ad67d04a901`. Phone, website and business status were
compared before/after and remained unchanged. No review was approved or applied and
no outreach was sent. The live screenshot shows this actual result, not a fixture.

Screenshots: `outputs/client-import-dd0b82ea/live-agent-website-check.png` and
`outputs/client-import-dd0b82ea/live-agent-review.png`.
