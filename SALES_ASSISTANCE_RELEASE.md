# Sales assistance — deployed 14 December 2026

Release `20261214-sales2` is live at https://finder.neorizsolutions.com for Neoriz Solutions and Emblingo Technologies.

## Using the features

1. Open **Sales Desk**. **Today's sales shortlist** shows up to 10 leads, with priority points, recorded reasons and a suggested next action. Rankings use saved facts; points are not purchase probabilities. Closed leads, future reminders, demo listings and recorded opt-outs are excluded. Up to 1,000 accessible eligible records are evaluated.
2. For optional AI wording or a briefing, select the Google Gemini consent checkbox. A shortlist briefing sends up to 10 evidence snippets. Follow-ups send the selected lead's facts and clipped notes. Proposals also send the scope and terms entered for that draft. These requests can incur provider charges and use the existing server-wide daily AI quota.
3. Choose a lead and use **Personalized follow-up** below its conversation brief. Prepare a draft, inspect the evidence and optional AI wording, and use the editor to review it. AI wording is applied to the editor only when you select it.
4. Choose **Proposal**, select a service and enter reviewed scope. Pricing, currency, delivery and payment terms come only from your entries. Omitted commercial terms remain unagreed. AI can suggest a separate cover note; it does not rewrite the scope or prices in the proposal.
5. Copy the edited draft or download a printable HTML proposal. Open the HTML in a browser to print or save as PDF. Draft edits exist only on the current page: copy or download before leaving or selecting another draft.

Generating, editing, copying and downloading do not send messages, create CRM tasks, change stages, replace notes or record a proposal as sent. Any actual CRM update remains a separate manual action in the existing CRM. Provider failures retain the saved-facts draft and show a warning.

## Verification

- 84 backend tests, 38 Python tests and seven frontend tests passed. Frontend production build and lint passed.
- Tests cover company isolation, spoofed-company rejection, consent before AI calls, opt-outs, future reminders, exact proposal terms, unknown pricing, unsupported AI citations, provider fallback, unchanged CRM state and escaped printable HTML.
- Candidate images were built independently of the running release. Isolated PostgreSQL/HTTP checks passed for both companies, including shortlist, follow-ups, proposal validation, exports, CRM access and Python audits.
- Three real Gemini calls tested the shortlist briefing, personalized follow-up and proposal cover note against synthetic evidence in a disposable database. Citations were validated, proposal terms remained exact, and the lead records and timelines stayed unchanged.
- Public HTTPS readiness and Sales Desk returned HTTP 200. Deployed assets contain all three features and their review notice. Authenticated live checks passed for both company scopes and the new draft endpoints where eligible leads were available. No real CRM evidence was sent to Gemini during production acceptance.
- No new visual browser walkthrough was performed for this release. The workstation browser tool previously failed to launch with process error 1920; build, helper tests, authenticated HTTP checks and real-provider tests supplied the current verification.

## Deployment and recovery

- Source archive SHA256: `556661d8a395a6ca1fc17a627afec2e99ef4a4a3b215a56046efad472c64e24e`.
- Restore-tested backup: `/opt/aio-finder/deploy/state/backups/aio-20261213T202917Z.dump`.
- Additional activation backup: `/opt/aio-finder/deploy/state/backups/aio-20261213T202945Z.dump`.
- No production schema migration was needed or run.
- Production fingerprints and non-release configuration matched the baseline: 6 users, 7,048 businesses, 22 leads, 25 timeline entries, 22 website analyses, 22 lead scores, 7 search histories and 15 location histories.
- Before/after fingerprints: `deploy/state/salesassist20261214-before.json` and `deploy/state/salesassist20261214-after.json`.
- Previous release `20261214-sales1`, its images, configuration and source snapshot are retained for rollback.

The AI service has no message-sending or CRM-writing tools. Suggestions still require factual review, especially dates, objections, commitments and commercial terms. Google Places, SMTP and automatic message sending were not enabled by this release.
