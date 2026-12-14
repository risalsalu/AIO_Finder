# Training guide — deployed 14 December 2026

Live: https://finder.neorizsolutions.com/training
Release: 20261214-training2
Source archive: /home/ubuntu/aio-training2-20261214.tar.gz
SHA256: d9785cb8849b8f1d3f9c7d8a27f8d95492a270664dc9560a3a17ff1756446e2c

Both workspaces now have Start Here → Training guide in desktop/mobile navigation.
The protected page follows the active or locked company context. It includes 17 learning sections, 49 real reference screenshots, numbered instructions, search, screenshot enlargement/keyboard dismissal, 14 AI task examples, six synthetic scenarios and downloadable test proposals. All examples are labelled fictional. The shared sign-in reference is included. Static files use /training-assets to avoid colliding with the /training page route.

## Verification

- Production build and lint passed; 9 frontend tests passed, including company image completeness, synthetic downloads and the static-directory route regression.
- Candidate isolated PostgreSQL/HTTP checks passed: CRM, deterministic audit persistence, discovery, owner/company separation, review revisions, approval/explicit Apply, stale changes, knowledge, interactions, recorded values and four export formats.
- 18 isolated browser checks passed for both company users and main administrator: all 17 sections/24 company images per workspace, locked-company behavior, module filtering/empty state, zoom/Escape, previous/next, 14 task examples, practice downloads, mobile navigation/overflow at 390px and 320px, dark mode and company switching.
- Dark theme additionally checked after render: body rgb(13,16,22), background variable 220 26% 7%; screenshot theme-confirmation.png.
- 7 live HTTPS browser checks passed: anonymous redirect, both company guides, screenshots and practice downloads. No page errors, failed HTTP requests or unexpected writes.
- API/agent/database health, sales/review regressions, authorization, exports and session rotation/revocation passed after activation.
- All 13 application-table row counts/content fingerprints and non-release configuration remained unchanged.
- HTTPS page and screenshot delivery returned 200.
- No model generation, new connection, message delivery, schema migration or production CRM/knowledge/review write was performed.

## Backups and rollback

Pre-deployment backup restore checked: deploy/state/backups/aio-20261213T214136Z.dump.
Activation backup verified: deploy/state/backups/aio-20261213T214255Z.dump.
Post-deployment backup restore checked: deploy/state/backups/aio-20261213T214409Z.dump.
Filenames use UTC. All 13 restored application-table counts matched.

Previous release 20261214-review1 retained.
Rollback source: /home/ubuntu/aio-before-20261214-training2-source.tar.gz.
Private rollback environment: /opt/aio-finder/deploy/state/pre-20261214-training2.env.
Sensitive backups/configuration remain server-side. No production dump or secrets were exported.

Temporary test databases/containers and the browser runtime image were removed.
Browser evidence: candidate-training-results.json and live-training-results.json.
