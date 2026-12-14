# AIO Finder — module walkthrough

Prepared 14 December 2026. Applies to Neoriz Solutions and Emblingo Technologies.

**Screenshot status:** Completed: 49 real screenshots from the deployed release in a disposable test environment. Open index.html to switch companies and inspect every module. No production test records were created.

**Test-data status:** test-data.json and test-data.csv are illustrative synthetic scenarios for manual testing, not a native bulk-import contract. They have not been imported into production. All example amounts, names, domains and notes are fictional. These six scenarios were also seeded in the disposable screenshot database. Additional acceptance/layout fixtures appear in some images. Optional Gemini was disabled; Workbench screenshots show checklist mode.

## Daily routine for either company

1. Select the correct company.
2. Open Sales Desk and inspect due follow-ups and relevant gaps.
3. Read the lead facts; prepare a short message or proposal.
4. Save drafts to Review queue; check evidence, wording and company.
5. Approve the correct version. Send messages yourself; approval never sends them.
6. After a real conversation, propose notes, stage, reminder and interaction in AI Workbench.
7. Review → Approve → Apply the structured change. Check the resulting CRM record.

## Company workspace

Open: https://finder.neorizsolutions.com/select-company

Select Neoriz Solutions or Emblingo Technologies before working. Confirm the company name in the workspace. Main admin can switch; company users stay in their own company.

**Exercise:** Repeat the same exercise separately for each company. Their knowledge, review drafts and CRM records must remain separate.

## Sales Desk

Open: https://finder.neorizsolutions.com/sales

Start here each morning. Filter Open leads, Follow-ups due, No listed website or Audit gaps. Select a business, read its saved facts and message draft, then Save for review. Open CRM to record the next step.

**Exercise:** TEST Harbour Bakery has no listed website. Offer website development. Do not claim that a website does not exist everywhere or invent lost orders.

## Overview

Open: https://finder.neorizsolutions.com/dashboard

Check the workspace summary and saved lead activity. Use it to understand your current workload before opening individual records.

**Exercise:** Compare totals with the CRM filters. Synthetic counts are demo data, not sales performance.

## Find Leads

Open: https://finder.neorizsolutions.com/discovery

Choose an area/category and service criteria, inspect results and contact details, then deliberately import useful businesses into CRM. Provider availability and saved information determine what appears.

**Exercise:** Try restaurant + Kochi + website service in a test environment. A live search may access existing listing providers; this walkthrough did not run a new external search.

## Map Search

Open: https://finder.neorizsolutions.com/search

Explore businesses around a location and radius. Inspect a listing before saving it. Geographic proximity alone is not evidence of purchase intent.

**Exercise:** Use a small radius and inspect address/category accuracy. Test coordinates are synthetic; do not interpret their map location as a real business.

## Saved Businesses

Open: https://finder.neorizsolutions.com/directory

Revisit saved listings and inspect available business details. A listing is a source record; use CRM for ownership, stages and next actions.

**Exercise:** Find TEST Harbour Bakery by its name. Check missing fields rather than filling them with guesses.

## Daily Leads

Open: https://finder.neorizsolutions.com/scheduled-leads

Review scheduled discovery results, filters, run status and import selections. Admin settings control region, time, categories and service criteria. This is discovery; the Sales Desk shortlist prioritizes CRM work.

**Exercise:** Inspect the schedule and recent-run status. Do not enable a demo schedule against live providers. An empty result set is valid until a discovery run supplies records.

## CRM Pipeline

Open: https://finder.neorizsolutions.com/crm

Open a lead to inspect business facts, audit signals, owner, stage, notes, reminders and sales tools. Pipeline: New Lead → Contacted → Follow Up → Meeting Scheduled → Proposal Sent → Negotiation → Won / Lost.

**Exercise:** For review-first changes, use AI Workbench’s structured CRM proposal and Review queue. Existing direct CRM editing is a separate manual action; do not assume every ordinary edit passes through the queue.

## Personalized follow-ups

Open: https://finder.neorizsolutions.com/sales

In Sales Desk, select a lead, scroll to Prepare your next step and choose Personalized follow-up. Read the saved notes and detected gap; generate a draft and save it to review. Copy/send manually only after checking the approved wording.

**Exercise:** For TEST Palm Salon: notes say the owner requested a booking discussion on Friday. Ask which time suits; do not invent an agreed meeting time.

## Proposal generator

Open: https://finder.neorizsolutions.com/sales

Choose the relevant service, enter the agreed scope, amount/currency, timeline and terms yourself, generate and review the proposal, then download the printable HTML. Check the selected company and recipient before sharing.

**Exercise:** TEST ONLY: website development; menu, contact page and enquiry form; INR 12,000; two weeks after content receipt. These values are fictional inputs, not either company’s approved prices or commitments.

## Follow-ups

Open: https://finder.neorizsolutions.com/follow-ups

Review due reminders, open the related CRM lead and prepare the next conversation. After the real interaction, propose accurate notes, stage and the next reminder for review.

**Exercise:** TEST Palm Salon has a due reminder. Review the record, prepare a draft, then set the next step only after the owner’s actual response.

## CRM Assistant

Open: https://finder.neorizsolutions.com/assistant

Ask questions grounded in accessible CRM records. Confirm names and underlying records before acting. Optional Gemini depends on the existing configured service; do not paste secrets or assume generated text is a verified fact.

**Exercise:** Ask: Which saved leads have no listed website? Verify the answer against their website fields. The disposable demo runs without external AI, so an unavailable-provider response is expected there.

## Review queue

Open: https://finder.neorizsolutions.com/reviews

Filter Pending, Approved, Rejected, Applied or All. Open a draft, inspect its evidence, edit or reject it, and approve the right version. For structured CRM changes, interactions and deal facts, Apply is a separate action after approval.

**Exercise:** Approve a message: CRM must stay unchanged and nothing is sent. Approve a CRM stage proposal: stage stays unchanged until Apply. If CRM or approved knowledge changed meanwhile, regenerate/revise and review the fresh version.

## Company knowledge

Open: https://finder.neorizsolutions.com/knowledge

Add services, pricing, portfolio, terms, FAQ or playbook entries for the selected company. Save a draft, have an admin check and approve it, and inspect version history. Editing an approved entry withdraws approval.

**Exercise:** Use a TEST service entry with factual service scope only. Ask a knowledge question after approval. A source URL is a reference, not proof that the page was fetched. Production’s initial service entries are drafts, requiring your approval.

## AI Workbench

Open: https://finder.neorizsolutions.com/workbench

Select a task, optionally select a lead, paste the relevant context and generate. Inspect the evidence and save useful outputs to review. Structured record forms propose CRM changes, interactions or deal facts; they do not apply automatically.

**Exercise:** Paste: Owner asked for website scope by Friday; no budget agreed. Expected next action: prepare scope and ask for a suitable follow-up time. Never turn this into a budget commitment or a won deal.

## Sales insights

Open: https://finder.neorizsolutions.com/insights

Review stalled leads, missing next steps/contact details, possible duplicates, recorded agreement totals by currency and renewal dates. Inspect the linked lead before changing anything.

**Exercise:** A duplicate alert is a suggestion for investigation. Recorded value is entered agreement data, not a revenue forecast. Predictive forecasting is disabled.

## Admin Center

Open: https://finder.neorizsolutions.com/admin

Check database/API and local Python agent health, user management and available maintenance controls. Admin-only actions affect the shared system, so inspect their purpose before running them.

**Exercise:** Read health indicators. Do not run bulk refreshes or change users merely to demonstrate the screen.

## AI Workbench task examples

| Task | Test input | What to check |
|---|---|---|
| Company knowledge Q&A | What website services do we offer? | Use approved company knowledge; missing pricing stays unknown. |
| Reply & objection assistant | Owner: We already have someone maintaining the site. | Acknowledge the response; ask a practical question without inventing defects. |
| Meeting preparation | Discuss the saved missing-HTTPS audit finding. | Prepare questions tied to the saved record. |
| Pasted transcript summary | Owner requested a menu page. Budget not decided. Call Friday. | Extract request, unknown budget and next action; no audio connection. |
| Proposal review | Scope: five pages. Price not confirmed. Delivery depends on content. | Flag missing commercial decisions; do not fill them in. |
| Unscheduled follow-up sequence | Prepare two gentle follow-ups about the saved website proposal. | Draft only; no scheduled sending. |
| Multilingual draft | Translate: Would Friday suit a short discussion about your website? | Check English, Malayalam, Hindi, Tamil or Arabic with a competent speaker. |
| Sales role-play | Practise answering a website-price objection. | Hypothetical exercise; not a CRM fact. |
| Won-client onboarding | Prepare a content checklist for this Won website lead. | Requires a Won lead; check approved scope. |
| Renewal preparation | Prepare a conversation about the recorded renewal date. | Use the entered agreement/date; do not assume automatic renewal. |
| Deal health review | Review next actions for this saved deal. | Point to notes and missing evidence. |
| Sales analysis | Summarize the accessible pipeline. | No invented conversion rates or predictive revenue. |
| Saved-facts business research | Summarize this listing and pasted owner notes. | No new web research or external connection. |
| Data quality review | Check missing contact details and possible duplicates. | Recommend verification; do not invent contact information. |

## Review workflow acceptance checklist

- Create a message draft. It appears Pending. No message is sent.
- Edit it. The latest version needs approval; check revision history.
- Approve it. No CRM field changes and no automatic delivery.
- Propose a CRM stage/reminder update. Approval alone leaves CRM unchanged.
- Apply the approved structured proposal. Only then confirm the new CRM values.
- Change the underlying lead after creating another proposal. Stale application must be rejected.
- Edit approved knowledge used in a draft. Review its withdrawn approval and refresh dependent drafts.
- Repeat with both companies. Confirm company A records/knowledge do not appear in company B.
- Record an opt-out as a reviewed inbound interaction. Check that automated outreach drafting is blocked for that lead.

These are expected behaviors to test, not a claim that every exercise in this document was run through the browser today.

## Example safe outreach

For TEST Harbour Bakery, Neoriz: “Hello, this is Neoriz Solutions. Your saved listing has no website link. Would you like to discuss a simple website with your menu and contact details?”

For TEST Summit Wholesale, Emblingo: “Hello, this is Emblingo Technologies. You mentioned tracking stock across two branches in spreadsheets. Would a short discussion about your inventory workflow be useful?”

For TEST Palm Salon: “Hello, following up on your request to discuss bookings on Friday. What time would suit you?”

Do not describe a category-based service suggestion as a detected defect. Missing audit flags mean unknown, not failed. No new inbox, WhatsApp, calendar, payment, signature or transcription connections are enabled. Optional existing Gemini can assist when configured and consented; deterministic tools remain available without it.



## Screenshot index and numbered instructions

All 13 navigation modules, company selection, Saved Businesses, follow-up and proposal tools are included. Use index.html for company switching and zoomable screenshots.

### Company workspace

1. Sign in with your own account.
2. For main admin, click Switch company and choose Neoriz Solutions or Emblingo Technologies.
3. Check the company badge before drafting or applying anything.

**Neoriz Solutions:** [company](screenshots/neoriz-company.png)

**Emblingo Technologies:** [company](screenshots/emblingo-company.png)

### Sales Desk

1. Open Sales Desk and read Today's sales shortlist.
2. Choose a due lead; read each reason rather than treating priority points as a purchase probability.
3. Use Search sales leads or the gap filters, select a lead, and inspect the conversation brief.
4. Save the useful wording to the review queue.

**Neoriz Solutions:** [sales](screenshots/neoriz-sales.png)

**Emblingo Technologies:** [sales](screenshots/emblingo-sales.png)

### Overview

1. Open Overview to inspect saved pipeline counts and available summaries.
2. Compare the summary with CRM records in the same company.
3. Choose a lead or relevant navigation module for the actual next action.

**Neoriz Solutions:** [overview](screenshots/neoriz-overview.png)

**Emblingo Technologies:** [overview](screenshots/emblingo-overview.png)

### Find Leads

1. Open Find Leads. Enter category, latitude, longitude and radius, or find an area first.
2. Choose Target service, Minimum priority and contact filters. Click Find & rank businesses.
3. Read the listed facts, confidence and evidence. Open Compare all services if needed.
4. Select relevant results and Import selected deliberately. Importing is a manual CRM action.

**Neoriz Solutions:** [discovery](screenshots/neoriz-discovery.png)

**Emblingo Technologies:** [discovery](screenshots/emblingo-discovery.png)

### Map Search

1. Open Map Search and review Discovery Parameters.
2. Set category, location/coordinates and radius, then click Discover Businesses.
3. Inspect the map marker/listing and its contact details before Import Lead.
4. Map position or a category alone does not confirm a sales opportunity.

**Neoriz Solutions:** [map](screenshots/neoriz-map.png)

**Emblingo Technologies:** [map](screenshots/emblingo-map.png)

### Saved Businesses

1. Open Browse saved businesses from Find Leads, or use the Saved Businesses link.
2. Search the library by business/category/city and apply service filters.
3. Inspect the listing and whether it is already in this company's CRM.
4. Source listings can be shared; CRM ownership, drafts and company knowledge are scoped separately.

**Neoriz Solutions:** [directory](screenshots/neoriz-directory.png)

**Emblingo Technologies:** [directory](screenshots/emblingo-directory.png)

### Daily Leads

1. Open Daily Leads and inspect recent run status and captured listings.
2. Filter by service, score, region or contact details, then review selected records.
3. Import only relevant results. Admins can inspect settings separately.
4. The screenshots show a disabled schedule and a seeded TEST run, not a real scraping run.

**Neoriz Solutions:** [daily-leads](screenshots/neoriz-daily-leads.png)

**Emblingo Technologies:** [daily-leads](screenshots/emblingo-daily-leads.png)

### CRM Pipeline

1. Open CRM Pipeline and choose a lead card.
2. Inspect saved notes, audit signals, stage, owner and reminder. Unknown audit data is not a failed audit.
3. For a review-first update, open AI Workbench and propose the change; then use Review queue.
4. Ordinary manual CRM fields can update directly. Use the Workbench flow when you want review before applying.

**Neoriz Solutions:** [crm](screenshots/neoriz-crm.png) · [lead-detail](screenshots/neoriz-lead-detail.png)

**Emblingo Technologies:** [crm](screenshots/emblingo-crm.png) · [lead-detail](screenshots/emblingo-lead-detail.png)

### Personalized follow-ups

1. In Sales Desk, search for a lead and select it.
2. Scroll to Prepare your next step → Personalized follow-up.
3. Click Prepare follow-up draft. Check the company, actual notes and requested next action.
4. Edit the message and click Save to review queue. Review before manually sending it.

**Neoriz Solutions:** [personalized-follow-up](screenshots/neoriz-personalized-follow-up.png)

**Emblingo Technologies:** [personalized-follow-up](screenshots/emblingo-personalized-follow-up.png)

### Proposal generator

1. In Sales Desk, select the lead, then Prepare your next step → Proposal.
2. Enter Service, Scope for this proposal, and any amount/currency, delivery estimate and terms you have reviewed.
3. Click Prepare proposal draft. Check the exact scope and commercial terms in the editable draft.
4. Save to review queue; after review, download the printable proposal. A download does not email or send it.

**Neoriz Solutions:** [proposal-input](screenshots/neoriz-proposal-input.png) · [proposal](screenshots/neoriz-proposal.png)

**Emblingo Technologies:** [proposal-input](screenshots/emblingo-proposal-input.png) · [proposal](screenshots/emblingo-proposal.png)

### Follow-ups

1. Open Follow-ups and inspect open deals and due reminders.
2. Filter by the client name and open the related CRM record.
3. Prepare the next message in Sales Desk.
4. After the actual response, propose the next stage/reminder in Workbench if it needs review. Direct reminder controls are manual edits.

**Neoriz Solutions:** [follow-ups](screenshots/neoriz-follow-ups.png)

**Emblingo Technologies:** [follow-ups](screenshots/emblingo-follow-ups.png)

### CRM Assistant

1. Open CRM Assistant and select the relevant knowledge scope/lead.
2. Enter a concrete question, such as Which saved leads have no listed website?
3. Only enable optional Gemini processing when you want the selected facts sent to the existing service.
4. Check cited CRM records before using an answer. The demo screenshot shows an input question with Gemini disabled.

**Neoriz Solutions:** [assistant](screenshots/neoriz-assistant.png)

**Emblingo Technologies:** [assistant](screenshots/emblingo-assistant.png)

### Review queue

1. Open Review queue and select a Pending draft.
2. Compare the proposed text/structured fields with the current CRM record and saved evidence.
3. Edit and save for review again, reject, or Approve for use.
4. Messages stay unsent. For approved structured changes, click Apply this approved change to CRM separately.
5. Reopen the CRM record to verify the result. Refresh stale proposals before applying.

**Neoriz Solutions:** [review-pending](screenshots/neoriz-review-pending.png) · [review-approved](screenshots/neoriz-review-approved.png) · [review-applied](screenshots/neoriz-review-applied.png) · [message-review](screenshots/neoriz-message-review.png)

**Emblingo Technologies:** [review-pending](screenshots/emblingo-review-pending.png) · [review-approved](screenshots/emblingo-review-approved.png) · [review-applied](screenshots/emblingo-review-applied.png) · [message-review](screenshots/emblingo-message-review.png)

### Company knowledge

1. Select the correct company and open Company knowledge.
2. Add actual scope/services, pricing, portfolio, FAQ, terms or playbook material as a draft.
3. An admin checks the entry and approves it. Open an entry to inspect content and history.
4. Editing approved content returns it to Draft. Only approved entries supply trusted company knowledge.

**Neoriz Solutions:** [knowledge](screenshots/neoriz-knowledge.png) · [knowledge-detail](screenshots/neoriz-knowledge-detail.png)

**Emblingo Technologies:** [knowledge](screenshots/emblingo-knowledge.png) · [knowledge-detail](screenshots/emblingo-knowledge-detail.png)

### AI Workbench

1. Open AI Workbench and choose a Tool and relevant Lead.
2. Paste only the actual reply, transcript, scope or question; choose the output language.
3. Click Prepare saved-facts checklist, or opt in to the existing Gemini service for an AI draft.
4. Inspect Evidence used and edit the result before saving it to the review queue.
5. For a CRM change, completed conversation or recorded agreement, use Propose a structured change, then review → approve → Apply.

**Neoriz Solutions:** [workbench](screenshots/neoriz-workbench.png) · [structured-change](screenshots/neoriz-structured-change.png)

**Emblingo Technologies:** [workbench](screenshots/emblingo-workbench.png) · [structured-change](screenshots/emblingo-structured-change.png)

### Sales insights

1. Open Sales insights and inspect stalled records, missing next steps/contact details and potential duplicates.
2. Open the linked CRM record to verify the issue before acting.
3. Read recorded agreement values by currency and review actual renewal dates.
4. These are recorded facts and rules. Predictive forecasting remains disabled; no revenue is inferred.

**Neoriz Solutions:** [insights](screenshots/neoriz-insights.png)

**Emblingo Technologies:** [insights](screenshots/emblingo-insights.png)

### Admin Center

1. Open Admin Center using an administrator account.
2. Read database, cache, worker and Python-agent status.
3. Inspect user-role administration and maintenance controls only when needed.
4. The disposable demo omits Redis and uses cache fallbacks. Do not treat its status as production status; no demo role/refresh action was executed.

**Neoriz Solutions:** [admin](screenshots/neoriz-admin.png)

**Emblingo Technologies:** [admin](screenshots/emblingo-admin.png)


Browser verification: 49 screenshots, no unresolved capture failures or page errors. Both proposals preserved fictional INR 12,000 and entered scope; both printable HTML files downloaded. Approval alone left each test lead unchanged; explicit Apply set Contacted, verified by API. Applied-review screenshots show the current changed-record banner because applying changed the linked lead; Applied status and Contacted confirm completion. Screenshots span before/after states. No messages were sent.
