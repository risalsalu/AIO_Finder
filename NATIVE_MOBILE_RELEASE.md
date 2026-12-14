# Native Android 2.0

The Android application now uses Flutter widgets and the existing HTTPS API at `https://finder.neorizsolutions.com`. It contains no WebView dependency or website renderer. The backend and production customer records were not modified for this release.

## Included workflows

Native sign-in, company selection, branded splash, Home/Sales Desk, overview, discovery, map search, saved businesses, daily leads and scheduler controls, client creation/editing, touch pipeline stages, notes, tags, assignments, reminders, follow-ups, Excel template/import, exports, contact links, website audit evidence, proposals/outreach, assistant, workbench, review/revision/approval/application, company knowledge, qualification, agreements, insights, reports, search history, activity, training, settings and role-gated administration.

Bottom navigation, native forms, light/dark themes and phone-width layouts replace the desktop website interface. Long-press a pipeline card to drag it into another stage.

## Authentication and network handling

Tokens and request snapshots are stored in encrypted Android storage. Passwords are never retained. The app rotates refresh tokens, checks sessions on resume, preserves sign-in through temporary network failures and clears protected navigation after revocation. Cached reads are scoped by user and company. Writes are not queued offline or automatically retried after ambiguous network failures.

The existing backend refresh lifetime is seven days and renews on successful rotation. Continued use can maintain sign-in; inactivity beyond expiry or signing in elsewhere can require authentication again. This release does not bypass that policy.

## Validation

- `flutter analyze`: no issues.
- `flutter test`: 41 passing tests covering session rotation, network failures, company isolation, revocation, phone layouts, validation and touch pipeline drag/drop.
- Android emulator acceptance against a disposable server: native sign-in, company selection, client/stage/note/reminder changes, sales/review/knowledge workflows, discovery import, scheduler contract, exports, native PDF generation, actual Android Excel picker, encrypted session restore and cross-company isolation.
- Production CRM data was not used for acceptance writes.
- Signed release build succeeded; Android APK verification passed. Certificate SHA-256: `12a58e83b6c866712b9dee10cb7e0560236a3590ab9815f589a71353dad5badc` (same certificate as 1.0).
- APK metadata: version code 2, minimum SDK 24, target SDK 36; ARMv7, ARM64 and x86_64.
- Fifteen emulator screenshots are in [reports/native-android](reports/native-android/README.md).

Physical-device testing and every external phone/email/WhatsApp app have not been performed. GPS, map tiles, discovery providers and optional AI depend on device permissions, network access and server availability. Live updates require internet; previously saved read snapshots can be displayed after fetch failures. Training reference images remain labelled historical fictional examples.

## Installation

The signed release uses package `com.neorizsolutions.aio_finder`, version `2.0.0+2`, Android 7 or newer, and the existing 1.0 release signing certificate. Install over 1.0 to upgrade. Sign in once in the native app; the old WebView browser session is not imported. Existing CRM records remain on the same server.

Source/build details: [mobile/README.md](mobile/README.md). Private signing material is excluded from source distribution.
