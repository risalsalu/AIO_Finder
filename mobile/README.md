# AIO LeadFlow Native — Android 2.1.1

A native Flutter client for the existing AIO LeadFlow APIs. Every app screen is built from Flutter widgets. There is no WebView, embedded browser, HTML app shell or downloaded website interface. The production backend remains https://finder.neorizsolutions.com.

## Features

- Branded Android launch screen and Flutter splash; native sign-in and main-admin company picker.
- Five primary tabs: Dashboard, Find Leads, Clients, Follow-ups and Review. Search, Map, Daily Leads and Saved Businesses are grouped under Find Leads; advanced tools live under Settings.
- Overview totals and native stage chart; sales shortlist and open-lead filters.
- Ranked discovery, saved businesses, GPS/place lookup, native Flutter map, map filters, provider evidence, imports and CSV/JSON/PDF reports.
- Daily top-20 results, history and administrator scheduler controls using the existing 9 AM IST server job.
- Native client forms, touch pipeline board, stage changes, assignees, notes, tags, reminders, quick-call buttons on CRM and discovery cards, contact links, website evidence and audit requests.
- Native Android Excel selection; preset workbook download, validated imports, and CRM CSV/XLSX/JSON/PDF exports.
- Outreach, follow-up and proposal drafts; text/HTML/native PDF exports; explicit save to review.
- Consent-based assistant, all workbench task types/languages, human review/revision/approval/apply, knowledge/history/approval, qualification evidence, recorded interactions and agreement facts.
- Insights, reports, search history, account activity, clients, training/reference images/downloads, role-gated administration, service health and logs.
- Native light/dark appearance and open-source license screen.

The app uses only existing server capabilities. External inbox/calendar/WhatsApp automation, native push notifications, autonomous outreach and offline writes are not added. Phone/email/WhatsApp buttons open the relevant installed app; the user completes any communication.

## Sessions and network behavior

Credentials are token pairs stored in Android encrypted storage; passwords are not retained. Refresh uses one shared in-flight operation, persists the pair together, renews near access-token expiry and checks on app resume. Transient network errors keep the saved session. Revoked/expired refresh credentials clear protected navigation and return to sign-in.

The existing server issues refresh tokens valid for **7 days**, renewed on successful rotation. Continued online use can maintain the session; being inactive/offline past the server expiry can require sign-in. Existing server behavior can also revoke an older session when the same account signs in elsewhere. The client does not bypass expiry or revocation.

Successful read snapshots are encrypted and scoped to user/company/request. Available snapshots can be shown with a saved-time/offline notice after a failed fetch. Reads have bounded retries; writes are not automatically replayed on network errors or queued offline. An unconfirmed save asks the user to refresh before retrying. Server version conflicts remain visible. Workspace changes invalidate pending results and prevent an old form from being replayed into another company.

## Build and installation

Flutter 3.44.8 / Dart 3.12.2, JDK 21, Android SDK 36. Minimum Android API 24 (Android 7).

```powershell
flutter pub get
flutter analyze
flutter test
flutter build apk --release
```

Release signing uses the existing private key from the parent repository's ignored `.local-agent/mobile-signing/` directory through ignored `android/key.properties`. Back up that key privately for future upgrades; it is excluded from source archives. The release package is `com.neorizsolutions.aio_finder`, version `2.1.1+6`, so it can update previously signed APKs. Native sign-in is required once when upgrading from the old WebView; its browser session is not imported. CRM records remain on the shared server.

The isolated debug app has the separate application ID suffix `.test`. Only debug builds allow local HTTP for acceptance. The final release uses the production HTTPS API.

## Validation

Targeted session/network/tenant tests, phone-layout tests and Android native UI/API acceptance are under `test/` and `integration_test/`. The integration test refuses to run writes unless its API URL is the private disposable test server. It uses synthetic accounts and records, not live customer data. Reports and native screenshots are stored in the parent repository under `reports/native-android/`.

Physical-device, phone-app, optional GPS and provider availability can vary. Map tiles require a network connection. Cached training text is bundled; its historical reference images are labelled as fictional website examples.
