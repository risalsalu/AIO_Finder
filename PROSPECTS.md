# Internal sales workspace

Open **Best Prospects** at `/prospects`. Discover/import businesses as before; use the prospect workspace to select a service, review evidence, and record qualification or sales outcomes. The existing `/crm` board retains deal stages, assignment, notes, tags and reminders.

Six services are supported: website development, redesign, WhatsApp automation, restaurant POS, custom software, and mobile applications. Scores are deterministic priority scores, not purchase probabilities. Missing websites and business categories only suggest qualification opportunities. Mobile/custom-software needs require team evidence. Audits older than 90 days do not raise redesign scores. Demo fixtures receive zero priority. Best prospects require 60+ for the selected service and exclude closed deals/demo fixtures.

Confidence describes the basis: Low for incomplete/category evidence, Medium for concrete recent audit findings, High for team-reported qualification. High is not independent verification. Record the source/date in evidence. `NoNeed`/`Lost`/`Won` suppress a service score; a later qualification can reopen it. Contact attempts alone do not establish need. Sales observations do not automatically move the overall deal stage because one account can have several service opportunities.

## Persistence and access

`GET /api/prospects` applies service, minimum score, confidence, search, due-reminder and best-prospect filters before pagination. Existing owner/admin rules apply to all reads/writes. Responses whitelist business fields and do not serialize user graphs. The initial implementation evaluates the full authorized set in memory; benchmark and move to indexed score projections before using it for very large datasets.

`POST /api/prospects/{leadId}/observations` appends versioned structured sales observations to the existing LeadTimeline table. It records actor/time, service, outcome, evidence, optional HTTP(S) source and a server-generated feature snapshot. No schema migration or real-database modification is needed to install the code. Evidence is retained as internal CRM data; do not include secrets. Timeline entries remain subject to existing lead deletion/retention behavior.

## Model training

No trained model is activated by this release. Current scores remain explicit rules. Real conversion effectiveness is unverified until sales outcomes exist.

Admins can retrieve `GET /api/prospects/training-data` through an authenticated session and save the JSON in a private location. It contains business identifiers, event times, services, outcomes and four binary feature values; it excludes names, contact details, evidence text and notes. Do not commit datasets or model reports. This endpoint reads the current application's CRM only and does not transfer production database backups or environment secrets.

Run locally:

```powershell
node backend/tools/train-prospects.mjs <private-observations.json> <new-private-model-report.json>
node --test backend/tools/train-prospects.test.mjs
```

The dependency-free experimental logistic baseline trains separately by service. It uses earliest saved observable features and latest won/lost label per business/service, keeps each business wholly in training or holdout, and refuses fewer than 200 labeled businesses or inadequate class representation. No-response is not a negative conversion label. Minimum counts do not guarantee adequacy. Reports include holdout Brier score, prevalence-baseline Brier score, top-20% precision and holdout win rate. Reports never activate themselves or overwrite existing files.

The four initial features are website presence, recent audit availability, detected WhatsApp contact, and food-service category. This deliberately limited baseline is a starting point, not a maximally trained model. Collect more discriminative, timestamped business/workflow facts and prospectively evaluate against rules before adding model inference. Account selection bias, repeated sales cycles and evolving circumstances require review. Holdout scores from synthetic tests establish mechanics only. A future-campaign evaluation and calibration are required before presenting purchase probabilities.

The workspace is deployed as release `20261210-crm1`. Desktop, tablet and mobile UI flows were tested with synthetic evidence in a disposable database. Live read-only CRM checks and a backup restore drill passed; existing production application-table content was preserved. See DEPLOYMENT.md for verification and rollback details. No real training-data export or real model training was performed; live scoring remains rules-based.
