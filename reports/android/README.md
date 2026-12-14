# Android APK checks — 14 December 2026

Application: `com.neorizsolutions.aio_finder`, version `1.0.0+1`, signed release.

The Flutter app embeds the complete HTTPS website and uses its existing APIs and role/company authorization. It requires internet access. Website screens are not separately rewritten in Dart. No backend deployment or CRM data migration was performed for this mobile release.

Verified:

- Android release build, APK v2 signature and private RSA-3072 signing certificate.
- Minimum Android API 24, target/compile API 36; ARMv7, ARM64 and x86-64 libraries included.
- Exact-origin allowlist unit test, rejecting HTTP, lookalike domains, credential URLs, alternate ports and file/JavaScript URLs.
- Isolated browser download-bridge tests: programmatically clicked Blob links, user-clicked download links, exact CSV/binary byte preservation and rejection of external-origin download requests.
- Signed APK installed and launched on a clean Android API 35 emulator.
- Existing administrator sign-in, company selection and navigation into Neoriz CRM.
- Excel template opened Android Save As and was saved as a 4,309-byte XLSX file.
- Upload Excel opened Android's system file picker. Selecting the saved blank template reached the existing API and returned “The workbook has no client rows.” No clients were created.
- Android back navigation returned to company selection; the test session was signed out.

The final rebuild adds light status-bar icons and Dart formatting/style fixes. App behavior and native file handling are unchanged from the device-tested build. Physical-device testing, optional location permission, external installed-app combinations and printing were not exhaustively exercised. Most web features share the existing website's implementation and prior web/API acceptance rather than independent mobile API implementations.

Emulator startup exposed slow background System UI/Wellbeing apps under limited workstation memory. Testing resumed after reducing emulator resolution and disabling Wellbeing in the disposable emulator. No AIO Finder application crash was observed during the successful checks.

Screenshots in this directory are development evidence. The APK, checksum and source archive are in `output/android/`. Private signing files are excluded from the source archive.
