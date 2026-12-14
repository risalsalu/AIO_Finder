# Daily top 20 and CRM Excel import

Deployed `20261214-daily20` on 14 December 2026 IST to https://finder.neorizsolutions.com.
Application archive SHA256: `93665fded05ad77352c80a6e8ab458e41b67f92b5a2d0827b082aba563e329f2`.

Daily discovery runs at 09:00 IST and replaces the current batch with the highest 20 scores. Qualification requires provider provenance, phone or valid email, category, city and either a missing website or a website audit gap from the past 30 days. Recently delivered prospects and businesses already in either CRM are excluded. Fewer than 20 qualifying results means a smaller batch; results are not padded. Missing website records do not confirm buying intent, and current providers do not establish new opening dates.

CRM cards can be dragged between stages; changes persist after reload. Cards show location/contact details and narrower columns show more stages. The stage selector remains available for touch and keyboard users. Header and import controls wrap on mobile.

Use CRM → Download template, fill client rows manually, then Upload Excel. Headers: Name, Category, Phone, Email, Website, City, Address, Status, Notes, Tags. Name and valid phone or email are required. Blank Status means New; stage names such as Follow Up are accepted. Uploads support up to 500 rows and 5 MB. Every row is validated before saving; any invalid row prevents partial imports. Duplicate name/city, phone or email is skipped within the active company. Imports create clients and timeline entries for the signed-in user and active company. No outreach is sent.

## Verification

- 96 backend unit tests, 9 frontend tests, ESLint and production build passed.
- Isolated PostgreSQL HTTP acceptance passed, covering CRM, discovery, authentication, reviews, company isolation and exports.
- Browser tests passed for both companies: template download, real XLSX upload, duplicate skips, whole-workbook rejection for invalid rows, native drag/drop persistence after reload, mobile rendering and schedule configuration. Screenshots: `reports/daily20/`.
- Live release acceptance confirmed all 13 application-table fingerprints unchanged before the requested reset.
- The workstation's external Overpass integration failed because its providers were unavailable. Live result volume depends on provider availability and completeness; selection tests use controlled provider responses.

## Requested two-company reset

The user explicitly selected both companies. After deployment, `deploy/reset-current-leads.sh` stopped writes, created `/opt/aio-finder/deploy/state/backups/aio-20261213T221842Z.dump`, restored it to a temporary database and verified that all 22 leads were recoverable. The temporary database was removed. The reset then removed 22 CRM leads and cascading timelines, plus four daily result/history cache entries. All 6 users, 7,048 business catalogue records, audits, scores and company knowledge were retained. No saved review/activity references existed.

Live checks confirmed both CRMs and daily result batches empty, XLSX templates available, scheduler enabled and Hangfire's persisted cron equal to `0 9 * * *`. Next run was 14 December 2026 at 09:00 IST. Previous configuration/images/source and database backups remain on the server. No schema migration was needed.
