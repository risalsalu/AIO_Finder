# In-app training guide release — 14 December 2026

Release: 20261214-training2. Adds /training under Start Here for both company workspaces and both navigation layouts. Authentication is inherited from PrivateLayout; company examples follow the existing active/locked company context. No new external connections or model calls are introduced.

The native page includes all 17 sections of the existing guide, 49 screenshots (24 per company plus the shared sign-in reference), numbered steps, section filtering, screenshot enlargement with Escape/close support, previous/next section navigation, all 14 AI tool examples, six synthetic scenarios and company-branded downloadable sample proposals. The screenshots refer to release 20261214-review1 and are labelled fictional; no production records are embedded. Static training assets contain test information only.

Only the selected module screenshots load into the page. Examples never write to CRM, approve knowledge or send messages. Live module links are explicit navigation; admin-only live actions still use the existing access checks. Source listings/admin infrastructure can be shared while operational CRM, knowledge and review records retain their company scope.

Scope: frontend, training assets and packaging/documentation. No schema migration or production data conversion.

Verification: frontend lint/build and asset/download regression tests; candidate isolated PostgreSQL/HTTP regression; browser testing for both company users and main administrator, desktop/mobile/dark layout, filtering, screenshots, zoom/keyboard dismissal, practice downloads, protected route and company switching. Deployment uses backup, retained prior images/source/config, tested-image activation, live read-only checks and application-table content fingerprints. Final outcomes and backup references are recorded in the deployment log.
