# CRM quality release — 14 December 2026

Production: https://finder.neorizsolutions.com

Activated `20261214-quality2` with no schema migration. Source SHA256:
`2b62d346e314f16a14b985a0c1203f5f0fa8be79978585eb74ae57fc806b4884`.

Pipeline columns use normal downward page scrolling and responsive stage rows. Each
card retains drag and drop and now offers a status dropdown. Closed business flags
exclude records from active CRM cards, discovery ranking/imports, daily results,
cached map results, and the sales shortlist. Historical records are retained.

The CRM contact check compares one uniquely matched Google Places name/location
against the saved phone, without replacing conflicting numbers. Missing credentials,
ambiguous identities, closed/non-operational listings, and phone differences leave
outreach paused. Matching a listing does not prove ownership or WhatsApp registration.
Evidence expires after one day and is invalidated by changing the saved phone.

## Production data review

29 Neoriz leads reviewed; Emblingo has no leads. One business, Blue Moon Beach Stay,
was excluded based on the user-provided Google closure screenshot. Its original phone
and CRM stage were retained. Grass Roots has conflicting public-source phone numbers;
its phone was retained and outreach is paused. The other 27 records remain
unconfirmed. OpenStreetMap-derived directory repetition was not treated as independent
verification. Personal client entries lacking a unique public business identity were
not assigned speculative matches.

Google Places is not configured in production. The live verification endpoint was
checked and correctly reports this limitation instead of marking numbers verified.
Full automatic verification requires a configured Google Places API key with access
to the Places Text Search service. No provider configuration or billing was changed.

Evidence is saved in contact-verification cache records and append-only CRM timelines.
The detailed review and original phones are retained privately on the server under
`deploy/state/quality20261214-review.json` and
`deploy/state/quality20261214-review-before.json`.

## Validation and recovery

113 backend tests, frontend build/lint, isolated PostgreSQL/API acceptance passed.
The deployment retained all 13 checked application-table fingerprints and non-release
configuration before the explicitly requested review updates. The review changed no
phone numbers or stages, excluded one business and added 29 evidence timeline entries.
Live API checks confirmed exclusion from daily/library results, 29 evidence records,
one phone conflict, no false matched labels and company isolation. Live HTTPS browser
checks confirmed the closed card is absent, conflicting phones cannot open WhatsApp,
and the corrected message asks about current operation and the business website.
No outreach was sent.

Backup: `deploy/state/backups/aio-20261214T105743Z.dump` on the server.
Previous configuration: `deploy/state/pre-20261214-quality2.env`.
Previous source archive: `/home/ubuntu/aio-before-20261214-quality2-source.tar.gz`.
Previous images remain available. Application rollback follows `DEPLOYMENT.md` and
does not undo the explicit CRM review. Use the private before-review evidence and
database backup to review a data reversal separately.

Live screenshots are saved in `outputs/client-import-dd0b82ea/live-crm-quality.png`
and `outputs/client-import-dd0b82ea/live-whatsapp-draft.png`.
