# CRM review and knowledge upgrade — deployed 14 December 2026

Release `20261214-review1` is live at https://finder.neorizsolutions.com for both companies. No new external account connections were enabled. Existing optional Gemini processing remains behind explicit consent.

## What is available

- **Review queue** (`/reviews`): database-backed message, proposal and workbench drafts; editable versions; evidence snapshots; approve/reject history; copy and printable proposal downloads. Editing an approved draft makes it pending again. Approval never sends a message.
- **Proposed CRM changes**: stage, notes and reminder changes can be saved for review. They need approval and a separate explicit Apply action. Changed CRM records, stale versions, changed/withdrawn knowledge sources and repeated application are rejected. Actual structured fields are shown separately from draft explanations.
- **Company knowledge** (`/knowledge`): separate services, pricing, portfolio, terms, FAQs and playbooks for each company. Entries start as drafts. Only an administrator can approve or withdraw a saved version. Editing approved content withdraws it until reapproved. Versions are retained. Reference URLs are stored as references and never fetched.
- **Starting knowledge drafts**: each company has one unapproved service-catalog entry containing only the six services and constraints supplied in the original project context. No prices, guarantees, portfolio cases or commercial terms were invented or approved by deployment.
- **AI Workbench** (`/workbench`): approved-knowledge Q&A, pasted-reply/objection assistance, meeting preparation, pasted-transcript summaries, proposal review, unscheduled message sequences, translation, clearly hypothetical coaching, won-client onboarding, renewal preparation, deal-health explanations, sales analysis, saved-facts research and data-quality review. Generated outputs remain editable drafts and can be explicitly saved to the review queue. Without AI consent, these tools provide labeled saved-facts checklists rather than claiming AI generation.
- **Reviewed conversation history**: manually enter a completed conversation, approve it, and explicitly apply it to the lead's interaction history. Recording outbound activity records something already completed; it does not send it. Reviewed inbound opt-outs suppress outreach drafts and the daily shortlist.
- **Recorded agreement facts**: actual values, currencies, expected close dates and renewal dates can be entered as proposals and applied only after review. Sales insights show the latest reviewed values per lead, separated by currency without exchange-rate assumptions.
- **Sales insights** (`/insights`): recorded pipeline counts, records without reminders, seven-day inactivity flags, missing contacts, potential duplicate groups and recorded renewal dates. No automatic merging or contact overwriting occurs.
- Existing Sales Desk messages, follow-ups and proposal drafts can now be saved for later review rather than kept only on the page.

## First use

1. Sign in as the main administrator and select the company.
2. Open Company knowledge, review the provided service-catalog draft, edit it if needed, save, reopen and approve the current version. Add actual prices, portfolio examples and terms as separate entries only when reviewed.
3. Use Sales Desk or AI Workbench, inspect the evidence and save useful drafts to Review queue.
4. Review the saved draft and its versions. Approve only the intended version. Messages remain for manual use. A structured CRM change needs a separate explicit Apply action.
5. Repeat in the other company workspace. Company-locked users cannot switch scope through a spoofed header.

## Scope limits kept explicit

Email/WhatsApp/calendar sync, external website research, public chatbots, e-signature/payment integrations and audio-file transcription are not enabled. Conversations and transcripts can be pasted and reviewed manually. Predictive forecasting and best-contact-time models remain disabled until reliable recorded outcomes and a validated model exist. These are not simulated with guessed probabilities. AI output still needs factual review. Knowledge retrieval considers up to 200 recent approved entries, with bounded excerpts; workbench CRM insights evaluate up to 1,000 accessible records.

## Tests and deployment

- 92 backend tests, 38 Python tests and seven frontend helper tests passed. Frontend build and lint passed.
- Isolated PostgreSQL/HTTP acceptance passed for both companies: draft persistence, revisions, approval without execution, explicit apply, stale-record rejection, tenant isolation, knowledge approval and history, reviewed interactions and actual-value reporting. The test database/containers were removed.
- Four real Gemini calls used synthetic data only: shortlist briefing, follow-up wording, proposal cover note and approved company-knowledge Q&A. No production CRM or knowledge was sent to Gemini by acceptance.
- Authenticated production checks passed for both companies, the four new screens' APIs, existing sales tools, exports, assistant consent handling and session refresh/logout. Public HTTPS and deployed UI assets were verified. No new visual browser walkthrough was completed; the workstation browser tool had previously failed to launch with process error 1920.
- Additive migrations were generated for PostgreSQL and SQL Server. The deployed PostgreSQL migration creates five tables plus indexes/foreign keys; existing CRM rows and tables are not rewritten or dropped. Production ran the tested migration explicitly before starting the candidate API.
- Source archive SHA256: `98509215d410486185e22dfc0b9afaa63af97ce3bfdf0274117e191b998fe432`.
- Pre-deployment restore-tested backup: `deploy/state/backups/aio-20261213T205647Z.dump`; activation backup: `deploy/state/backups/aio-20261213T205701Z.dump`.
- Post-deployment backup `deploy/state/backups/aio-20261213T205915Z.dump` was restored into a temporary database and all 13 application-table counts matched, including the new knowledge/review tables.
- The eight original application-table fingerprints and non-release configuration matched the baseline: 6 users, 7,048 businesses, 22 leads, 25 timeline entries, 22 audits, 22 scores, 7 search histories and 15 location histories.
- Two unapproved service knowledge entries and their two initial revisions were then intentionally entered through the authenticated app. No review messages, interactions, commercial values or proposed CRM changes were inserted into production as test fixtures.
- Baselines: `deploy/state/review20261214-before.json` and `review20261214-after.json`. Previous release `20261214-sales2`, its images, private environment and source snapshot are retained. Rollback restores the previous images/configuration while retaining the additive tables; it does not delete review data.
