# Simplified navigation — 14 December 2026

Website release: `20261214-simple-nav1` (live).
Android release: `2.1.0+5`, package `com.neorizsolutions.aio_finder`.

The website and Android app now have five main sections: Dashboard, Find Leads, Clients, Follow-ups and Review. Search, Map, Daily Leads and Saved Businesses are grouped under Find Leads. Help, company knowledge, AI tools, insights and role-gated administration remain accessible through Settings. Existing website URLs and server permissions are preserved.

Validation: frontend build and targeted ESLint passed; Flutter analysis passed and all 47 tests passed, including tab switching and embedded review at phone width. Isolated PostgreSQL/API acceptance passed. Production verification confirmed all 13 application-table content fingerprints unchanged. Live desktop and mobile navigation checks passed without CRM writes or horizontal overflow.

The signed universal APK was accepted by Android and its native activity launched successfully in the disposable emulator. Package version code 5, minimum Android 7/API 24, target API 36. Signing certificate matches the previous APK. No physical-device testing was performed.

APK: `outputs/android/AIO-LeadFlow-2.1.0.apk`.
SHA-256: `e2fd10dbe47493dd58a702e42547ff2eafee44d6c16b1a086b085440122119f7`.

Live screenshots: `outputs/client-import-dd0b82ea/live-simple-settings.png`, `live-simple-clients.png`, `live-simple-mobile-menu.png` and `live-simple-mobile-find.png`.

Build note: use `flutter build apk --release` with the pinned Flutter 3.44.8 SDK. The `--no-pub` invocation retained a test-only plugin in its generated Android registrant and failed release compilation; normal plugin regeneration resolved it. Keep other Flutter commands from rewriting generated plugins while the release build runs.
