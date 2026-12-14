# Verified daily discovery

Daily discovery now runs: discover → verify business → find official website →
check contact → assess website need → shortlist. The existing 09:00 IST schedule,
Kerala priority categories, configured minimum score and twenty-result maximum
remain. Up to sixty candidates are checked per discovery run.

Qualification rules:

- Independent Google Places verification needs a unique name match within 200 m
  and an operational status. Closed, temporarily closed and ambiguous matches
  cannot reach the shortlist through that provider check.
- An independently fetched official website matching business name and city can
  corroborate identity when Google Places is unavailable. It does not establish
  operational status independently.
- Public phone format alone is insufficient. A saved phone must match the
  independently resolved business listing or identity-matched official website.
  Conflicting numbers stay in review; saved contacts are not overwritten.
- A discovered website is audited before any website-development recommendation.
  A fresh qualifying HTTPS/SEO observation can support a redesign prospect;
  healthy websites are excluded. Audit failures cannot become website defects.
- A new-website prospect requires independently verified business/contact data,
  completed official website search without fetch failures, and no unresolved
  known website. Search absence remains a prospecting signal, not proof that no
  website exists or that the owner wants to buy.
- Cached evidence lasts at most twenty-four hours. Changes to business identity,
  location, phone, website, category or provider details invalidate it immediately.
- Daily list and import both enforce the same fresh proof. Legacy candidates do
  not receive a verification exemption. Buying interest remains unconfirmed.

The web daily leads page contains the review queue, six-stage evidence and
source links, batch progress, and an administrator recheck action. The installed
mobile app receives the stricter daily shortlist through its existing endpoint;
the detailed review UI is available on the web.

Endpoints: GET /api/scheduled-leads/review; POST /api/scheduled-leads/verify (admin,
discovery rate limit). Evidence and batch state use existing durable ApiCaches;
no schema migration or new outreach action was introduced.

Validation: 165 backend tests, 71 agent tests, and 9 frontend tests passed.
Frontend production build and focused lint passed. A pre-existing Node test
resolution issue was fixed by making the opportunity TypeScript import explicit.
The final batch-progress changes also passed 22 targeted backend tests.

Live release: qualification-1797262118256113565. API, agent and web healthy;
both companies' proof gate and review endpoint verified; new web asset verified.
Database backup and previous images/source retained for rollback. Google Places
is not configured on the live server: absent-website candidates require that
provider connection before their business/contact checks can pass. A current
twenty-record recheck was queued as job 119.

Recheck completed: twenty records processed, zero verified shortlist entries,
eleven held for verification review, nine excluded. All eleven unresolved
businesses lack independent business/phone corroboration; six also have an
incomplete or unresolved website search. No uncertain candidate was promoted
to fill the daily quota. Next scheduled start: 15 December 2026, 09:00 IST.
