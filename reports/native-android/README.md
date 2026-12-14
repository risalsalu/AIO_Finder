# Native Android acceptance screenshots

Captured from the Flutter Android application in a disposable Android emulator against synthetic company workspaces. No production customer records appear in these captures.

The native flow passed end to end, including Android's Excel picker, API writes, review approval/application, exports, encrypted storage restore and cross-company isolation. The separate Flutter suite passed 41 tests and static analysis reported no issues.

Screens: login, home, client, pipeline, sales draft, workbench, company knowledge, review, map search, daily leads, follow-ups, More, insights, training and second-company home.

The map capture uses synthetic cached coordinates and verifies native markers/results. Public map-tile availability and GPS behavior on a physical device were not exhaustively verified.

![Native Home](native-home.png)

![Native pipeline](native-pipeline.png)

![Native client](native-client.png)

See [release notes](../../NATIVE_MOBILE_RELEASE.md) for session policy, coverage and installation details.
