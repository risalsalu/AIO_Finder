# Opportunity label release — 14 December 2026

Website release: `20261214-opportunity-label2` (live).
Android APK: `2.1.1+6`, `com.neorizsolutions.aio_finder`.

Unverified website opportunities previously displayed as the fixed low-confidence 45/100 now display “Potential opportunity — needs verification”. Applied to daily and discovery cards, service comparisons, native details/qualification and CSV presentation. Other service/confirmed scores remain numeric. Server-side filtering/ranking is retained; no business or CRM fields were changed.

Validation: frontend build, TypeScript and targeted ESLint passed; Flutter analysis clean and all 48 tests passed, including an unverified/qualified-score rendering test. Signed APK built and certificate verified against the existing release identity (version code 6; min API 24, target API 36). Website passed isolated acceptance and live production fingerprint checks. Live screenshots verified the label on 19 actual cards at desktop and 390px phone widths; business titles retain readable width and no horizontal overflow occurs.

APK: `outputs/android/AIO-LeadFlow-2.1.1.apk`
SHA-256: `1796bd954a86d25a1dadf42ee148d2e02f80d161f856a859ef1eee66ef452534`
Screenshots: `outputs/client-import-dd0b82ea/live-opportunity-label.png`, `live-opportunity-label-mobile.png`.
