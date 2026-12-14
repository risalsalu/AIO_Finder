import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:ui' as ui;
import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:file_picker/file_picker.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:dio/dio.dart';
import 'package:aio_finder/main.dart';
import 'package:aio_finder/core.dart';
import 'package:aio_finder/ui.dart';

import 'package:aio_finder/sales.dart';
import 'package:aio_finder/discovery.dart';
import 'package:aio_finder/reviews.dart';
import 'package:aio_finder/workspace.dart';

final captureKey = GlobalKey();
Future<void> settle(WidgetTester tester) async {
  await tester.pumpAndSettle(
    const Duration(milliseconds: 100),
    EnginePhase.sendSemanticsUpdate,
    const Duration(seconds: 40),
  );
}

Future<void> wait(WidgetTester tester, Finder finder) async {
  for (var i = 0; i < 50; i++) {
    await tester.pump(const Duration(milliseconds: 250));
    if (finder.evaluate().isNotEmpty) return;
    await Future<void>.delayed(const Duration(milliseconds: 150));
  }
  throw TestFailure('Native control was not found: $finder');
}

Future<void> tap(WidgetTester tester, Finder finder) async {
  await wait(tester, finder);
  await tester.ensureVisible(finder.first);
  await tester.pump(const Duration(milliseconds: 300));
  await tester.tap(finder.first);
  await tester.pump(const Duration(milliseconds: 500));
}

Future<void> fill(WidgetTester tester, String label, String value) async {
  final f = find.widgetWithText(TextFormField, label);
  await wait(tester, f);
  await tester.ensureVisible(f.first);
  await tester.enterText(f.first, value);
  await tester.pump(const Duration(milliseconds: 250));
}

Future<void> shot(WidgetTester tester, String name) async {
  await tester.pump(const Duration(milliseconds: 300));
  final boundary =
      captureKey.currentContext!.findRenderObject()! as RenderRepaintBoundary;
  final image = await boundary.toImage(pixelRatio: 1.25);
  final png = await image.toByteData(format: ui.ImageByteFormat.png);
  await File(
    '${Directory.systemTemp.path}/$name.png',
  ).writeAsBytes(png!.buffer.asUint8List());
  image.dispose();
  debugPrint('NATIVE_SCREENSHOT $name.png');
}

Future<void> page(WidgetTester tester, Widget screen) async {
  final root = tester.element(find.byType(NativeShell));
  unawaited(launch(root, screen));
  await settle(tester);
}

Future<void> back(WidgetTester tester) async {
  Navigator.of(tester.element(find.byType(Scaffold).last)).pop();
  await settle(tester);
}

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();
  testWidgets(
    'native mobile UI and existing APIs end to end in disposable company workspaces',
    (tester) async {
      expect(
        origin,
        'http://10.0.2.2:15089',
        reason: 'Never run mutation acceptance against production',
      );
      await const FlutterSecureStorage().delete(key: 'native-session-v2');
      final clientName =
          'NATIVE Clinic ${DateTime.now().millisecondsSinceEpoch.toString().substring(8)}';
      final api = Api();
      await tester.pumpWidget(
        RepaintBoundary(
          key: captureKey,
          child: FinderApp(api: api),
        ),
      );
      await api.initialize();
      await settle(tester);
      await shot(tester, 'native-login');
      await fill(tester, 'Work email', 'admin@deployment.invalid');
      await fill(tester, 'Password', 'DisposableUiTest-2026!Only');
      await tap(tester, find.text('Sign in'));
      await wait(tester, find.text('Choose your company'));
      await tap(tester, find.text('Neoriz Solutions'));
      await wait(tester, find.byType(NativeShell));
      await settle(tester);
      await shot(tester, 'native-home');
      expect(api.company, 'neoriz');
      debugPrint('PASS native login and company selection');

      await tap(
        tester,
        find.descendant(
          of: find.byType(NavigationBar),
          matching: find.text('Clients'),
        ),
      );
      await tap(tester, find.text('Add client'));
      await fill(tester, 'Business name', clientName);
      await fill(tester, 'Business category', 'Clinic');
      await fill(tester, 'Phone', '+91 98470 22222');
      await fill(tester, 'City', 'Kochi');
      await tap(tester, find.text('Save'));
      await wait(tester, find.text(clientName));
      final all = rows(
        await api.call('/api/lead', query: {'pageSize': 1000}, cache: false),
      );
      final lead = all.singleWhere(
        (l) => obj(l['business'])['name'] == clientName,
      );
      final id = text(lead['id']);
      await tap(tester, find.text(clientName));
      await wait(tester, find.text('Client details'));
      await shot(tester, 'native-client');
      final stage = find.byWidgetPredicate(
        (w) => w is DropdownButtonFormField<int>,
      );
      await tap(tester, stage);
      await tap(tester, find.text('Contacted').last);
      expect(obj(await api.call('/api/lead/$id', cache: false))['status'], 2);
      await tap(tester, find.byTooltip('Edit notes'));
      await fill(
        tester,
        'Notes',
        'Owner asked for a five-page website. Follow up next week.',
      );
      await tap(tester, find.text('Save'));
      expect(
        text(obj(await api.call('/api/lead/$id', cache: false))['notes']),
        contains('five-page'),
      );
      await api.call(
        '/api/lead/$id/reminder',
        method: 'PUT',
        data: {
          'reminderDate': DateTime.now()
              .toUtc()
              .subtract(const Duration(minutes: 5))
              .toIso8601String(),
        },
      );
      expect(
        rows(
          obj(
            await api.call(
              '/api/workspace/accounts',
              query: {'view': 'followups', 'dueOnly': true},
              cache: false,
            ),
          )['items'],
        ).any((l) => l['id'] == id),
        true,
      );
      debugPrint(
        'PASS native client creation, stage change, notes and follow-up API',
      );
      await back(tester);
      await tester.drag(find.byType(ListView).first, const Offset(0, 800));
      await settle(tester);
      await tap(tester, find.byTooltip('Board view'));
      await wait(
        tester,
        find.byWidgetPredicate((w) => w is LongPressDraggable<Obj>),
      );
      await shot(tester, 'native-pipeline');
      await tap(
        tester,
        find.descendant(
          of: find.byType(NavigationBar),
          matching: find.text('Dashboard'),
        ),
      );

      await page(tester, SalesDraftPage(id, clientName));
      await tap(tester, find.text('Prepare message'));
      await wait(tester, find.text('Save for review'));
      await shot(tester, 'native-sales-draft');
      await tap(tester, find.text('Save for review'));
      var queue = obj(
        await api.call(
          '/api/reviews',
          query: {'status': 'Pending'},
          cache: false,
        ),
      );
      expect(
        rows(
          queue['items'],
        ).any((r) => r['leadId'] == id && r['kind'] == 'message'),
        true,
      );
      await back(tester);
      final proposal = obj(
        await api.call(
          '/api/sales/proposal',
          method: 'POST',
          data: {
            'leadId': id,
            'service': 'Website Development',
            'scope':
                'Five pages, enquiry form, mobile layout and reviewed content.',
            'amount': 25000,
            'currency': 'INR',
            'timeline': 'Three weeks',
            'terms': '50% deposit; balance on approval',
            'allowExternalProcessing': false,
          },
        ),
      );
      expect(text(obj(proposal['draft'])['body']), contains('25000'));
      final follow = obj(
        await api.call(
          '/api/sales/follow-up',
          method: 'POST',
          data: {'leadId': id, 'allowExternalProcessing': false},
        ),
      );
      expect(obj(follow['draft']).isNotEmpty, true);
      debugPrint(
        'PASS outreach, proposal and follow-up drafts through native API client',
      );

      var knowledge = obj(
        await api.call(
          '/api/knowledge',
          method: 'POST',
          data: {
            'title': 'Native acceptance service',
            'category': 'services',
            'content':
                'We provide reviewed website development for local businesses.',
          },
        ),
      );
      await api.call(
        '/api/knowledge/${knowledge['id']}/approve',
        method: 'POST',
        data: {'version': knowledge['version']},
      );
      expect(
        rows(
          await api.call(
            '/api/knowledge/${knowledge['id']}/history',
            cache: false,
          ),
        ).length,
        2,
      );
      final generated = obj(
        await api.call(
          '/api/workbench/generate',
          method: 'POST',
          data: {
            'task': 'research',
            'leadId': id,
            'input': 'Summarise recorded website requirements only.',
            'language': 'English',
            'allowExternalProcessing': false,
          },
        ),
      );
      expect(text(generated['body']).isNotEmpty, true);
      await api.call(
        '/api/reviews',
        method: 'POST',
        data: {
          'kind': generated['kind'],
          'title': generated['title'],
          'body': generated['body'],
          'leadId': id,
          'knowledgeIds': generated['knowledgeIds'],
          'knowledgeVersions': generated['knowledgeVersions'],
          'providedContext': generated['providedContext'],
        },
      );
      await page(tester, const WorkbenchPage());
      await shot(tester, 'native-workbench');
      await back(tester);
      await page(tester, const KnowledgePage());
      await shot(tester, 'native-knowledge');
      await back(tester);

      final saved = obj(
        await api.call(
          '/api/reviews',
          method: 'POST',
          data: {
            'kind': 'crm-change',
            'title': 'Native reviewed stage update',
            'body': 'Owner agreed to a follow-up call.',
            'leadId': id,
            'crm': {
              'status': 3,
              'replaceNotes': false,
              'changeReminder': false,
            },
          },
        ),
      );
      final reviewId = text(obj(saved['draft'])['id']);
      await page(tester, ReviewDetail(reviewId));
      await tap(tester, find.text('Approve draft'));
      await tap(tester, find.text('Continue'));
      await wait(tester, find.text('Apply reviewed change to CRM'));
      await shot(tester, 'native-review');
      await tap(tester, find.text('Apply reviewed change to CRM'));
      await tap(tester, find.text('Continue'));
      expect(obj(await api.call('/api/lead/$id', cache: false))['status'], 3);
      await back(tester);
      debugPrint('PASS native review approval/apply and approved knowledge');

      final template = await api.call(
        '/api/clients/template',
        type: ResponseType.bytes,
        cache: false,
      );
      expect(List<int>.from(template).take(2).toList(), [80, 75]);
      try {
        await api.call(
          '/api/clients/import',
          method: 'POST',
          data: FormData.fromMap({
            'file': MultipartFile.fromBytes(
              List<int>.from(template),
              filename: 'empty-template.xlsx',
            ),
          }),
        );
        fail('An empty workbook must not import clients');
      } on ApiFailure catch (e) {
        expect(e.status, 400);
      }
      for (final format in ['csv', 'excel', 'json', 'pdf']) {
        final bytes = await api.call(
          '/api/lead/export',
          query: {'format': format},
          type: ResponseType.bytes,
          cache: false,
        );
        expect((bytes as List).isNotEmpty, true);
      }
      final pdf = await device.invokeMethod<List<int>>('createPdf', {
        'title': 'Native CRM report',
        'body':
            'NATIVE Acceptance Clinic\nWebsite requirements\nമലയാളം • العربية',
      });
      expect(ascii.decode(pdf!.take(4).toList()), '%PDF');
      debugPrint(
        'PASS Excel template/import validation, all four CRM exports and native PDF generation',
      );
      debugPrint('NATIVE_FILE_PICKER_WAITING');
      final picked = await FilePicker.pickFiles(
        type: FileType.custom,
        allowedExtensions: ['xlsx'],
      );
      expect(picked, isNotEmpty);
      expect((await picked.first.readAsBytes()).take(2).toList(), [80, 75]);
      debugPrint(
        'PASS actual Android Excel file picker and content URI reading',
      );

      final discovery = obj(
        await api.call(
          '/api/search/ranked',
          query: {
            'category': 'salon',
            'latitude': 10,
            'longitude': 20,
            'radius': 3,
            'service': 'Website',
            'contactableOnly': true,
            'minScore': 30,
          },
          cache: false,
        ),
      );
      expect(rows(discovery['items']).isNotEmpty, true);
      final business = text(
        obj(
          rows(
            discovery['items'],
          ).firstWhere((r) => r['existingLeadId'] == null)['business'],
        )['id'],
      );
      final imported = obj(
        await api.call(
          '/api/search/import',
          method: 'POST',
          data: {
            'businessIds': [business],
            'service': 'Website',
            'minimumScore': 30,
            'runId': discovery['runId'],
          },
        ),
      );
      expect(rows(imported['imported']).isNotEmpty, true);
      await page(
        tester,
        const DetailPage(
          'Native map search',
          DiscoveryScreen(
            mode: 'map',
            initialCategory: 'salon',
            initialLatitude: 10,
            initialLongitude: 20,
            initialRadius: 3,
          ),
        ),
      );
      await tap(tester, find.text('Search businesses'));
      await wait(tester, find.byType(FlutterMap));
      await tester.ensureVisible(find.byType(FlutterMap));
      await tester.pump(const Duration(seconds: 2));
      await shot(tester, 'native-map');
      await back(tester);
      final daily = obj(await api.call('/api/scheduled-leads', cache: false));
      expect(obj(daily['config'])['hour'], 9);
      expect(rows(daily['items']).length <= 20, true);
      for (final endpoint in [
        '/api/workspace/activity',
        '/api/workspace/searches',
        '/api/workspace/reports',
        '/api/workbench/insights',
        '/api/admin/users',
        '/api/admin/health',
        '/api/workspace/operations',
        '/api/workspace/quality',
        '/api/assistant/status',
      ]) {
        expect(await api.call(endpoint, cache: false), isNotNull);
      }
      await tap(
        tester,
        find.descendant(
          of: find.byType(NavigationBar),
          matching: find.text('Find Leads'),
        ),
      );
      await tap(tester, find.widgetWithText(ChoiceChip, 'Daily leads'));
      await shot(tester, 'native-daily');
      await tap(tester, find.text('Follow-ups'));
      await shot(tester, 'native-followups');
      await tap(
        tester,
        find.descendant(
          of: find.byType(NavigationBar),
          matching: find.text('Review'),
        ),
      );
      await shot(tester, 'native-review');
      await page(tester, const InsightsPage());
      await shot(tester, 'native-insights');
      await back(tester);
      await page(tester, const TrainingPage());
      await shot(tester, 'native-training');
      await back(tester);
      debugPrint(
        'PASS discovery/import, daily scheduler contract, reports, insights, admin and native training',
      );

      await api.selectCompany('emblingo');
      await settle(tester);
      try {
        await api.call('/api/lead/$id', cache: false);
        fail('Cross-company lead must be inaccessible');
      } on ApiFailure catch (e) {
        expect(e.status, 404);
      }
      expect(
        rows(
          await api.call('/api/lead', query: {'pageSize': 1000}, cache: false),
        ).every((l) => obj(l['business'])['name'] != clientName),
        true,
      );
      await shot(tester, 'native-emblingo');
      await api.selectCompany('neoriz');
      await settle(tester);
      // A second Api instance reads the actual Android encrypted vault, without logging in again.
      final restored = Api();
      await restored.initialize();
      expect(restored.signedIn, true);
      expect(restored.company, 'neoriz');
      await restored.call('/api/auth/me', cache: false);
      debugPrint(
        'PASS real Android secure-storage session restore and company isolation',
      );
      await api.logout();
      await settle(tester);
      expect(find.text('Welcome back'), findsOneWidget);
      debugPrint('PASS native sign-out; production database never used');
      debugPrint('NATIVE_COPY_SCREENSHOTS');
      await Future<void>.delayed(const Duration(seconds: 25));
    },
    timeout: const Timeout(Duration(minutes: 12)),
  );
}
