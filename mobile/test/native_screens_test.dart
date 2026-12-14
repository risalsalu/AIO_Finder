import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:aio_finder/core.dart';
import 'package:aio_finder/ui.dart';
import 'package:aio_finder/main.dart';
import 'package:aio_finder/crm.dart';
import 'package:aio_finder/discovery.dart';
import 'package:aio_finder/sales.dart';
import 'package:aio_finder/reviews.dart';
import 'package:aio_finder/workspace.dart';
import 'package:aio_finder/navigation.dart';
import 'widget_test.dart' as fixture;

dynamic payload(String path) {
  if (path == '/api/lead/summary') {
    return {
      'totalLeads': 0,
      'totalBusinesses': 0,
      'newLeads': 0,
      'meetings': 0,
      'proposals': 0,
      'clients': 0,
      'pipelineCounts': {},
    };
  }
  if (path == '/api/auth/me') return fixture.session();
  if (path == '/api/lead' ||
      path == '/api/admin/users' ||
      path.endsWith('/history')) {
    return [];
  }
  if (path == '/api/scheduled-leads') {
    return {
      'total': 0,
      'items': [],
      'config': {
        'enabled': true,
        'region': 'Kerala',
        'hour': 9,
        'minute': 0,
        'categories': ['clinic'],
      },
      'recentRuns': [],
    };
  }
  if (path == '/api/sales/shortlist') {
    return {'items': [], 'note': 'Saved facts only.'};
  }
  if (path == '/api/workbench/insights') {
    return {
      'openLeads': 0,
      'won': 0,
      'lost': 0,
      'missingContact': 0,
      'stalled': [],
      'missingNextStep': [],
      'duplicates': [],
      'values': [],
      'renewals': [],
      'forecasting': {'reason': 'More recorded outcomes are needed.'},
      'connections': 'No external inbox.',
    };
  }
  if (path == '/api/lead/client-1') {
    return {
      'id': 'client-1',
      'status': 1,
      'business': {
        'name': 'Mobile Test Clinic',
        'category': 'Clinic',
        'city': 'Kochi',
        'phone': '9847011111',
      },
      'timelines': [],
    };
  }
  if (path == '/api/reviews/draft-1') {
    return {
      'draft': {
        'id': 'draft-1',
        'kind': 'message',
        'title': 'Review test',
        'body': 'Saved draft',
        'status': 'Pending',
        'version': 1,
      },
      'stale': false,
      'knowledgeStale': false,
      'revisions': [],
    };
  }
  if (path == '/api/assistant/status') {
    return {'available': true, 'model': 'Configured assistant'};
  }
  return {'items': [], 'total': 0};
}

Api api() {
  final a = fixture.setup(
    fixture.FakeHttp((o) async => fixture.json(payload(o.path))),
    fixture.MemoryVault(),
    initial: {...fixture.session(), 'role': 'Admin', 'companySlug': null},
  );
  a.ready = true;
  return a;
}

Future<void> show(
  WidgetTester tester,
  Widget page, {
  bool standalone = true,
  Api? client,
}) async {
  tester.view.physicalSize = const Size(390, 844);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.resetPhysicalSize);
  addTearDown(tester.view.resetDevicePixelRatio);
  await tester.pumpWidget(
    page is FinderApp
        ? page
        : AppScope(
            api: client ?? api(),
            child: MaterialApp(
              theme: appTheme(false),
              home: standalone
                  ? page
                  : Scaffold(
                      body: ListView(
                        padding: const EdgeInsets.all(18),
                        children: [page],
                      ),
                    ),
            ),
          ),
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets(
    'touch long-press drag moves a lead into the next native pipeline stage',
    (tester) async {
      int savedStage = 1, writes = 0;
      final client = fixture.setup(
        fixture.FakeHttp((o) async {
          if (o.method == 'PUT') {
            savedStage = (o.data as Map)['status'] as int;
            writes++;
            return fixture.json({'message': 'saved'});
          }
          return fixture.json([
            {
              'id': 'drag-1',
              'status': savedStage,
              'business': {
                'name': 'Drag Clinic',
                'category': 'Clinic',
                'city': 'Kochi',
              },
            },
          ]);
        }),
        fixture.MemoryVault(),
      );
      await show(
        tester,
        const PipelineScreen(),
        standalone: false,
        client: client,
      );
      await tester.tap(find.byTooltip('Board view'));
      await tester.pumpAndSettle();
      final card = find.byType(LongPressDraggable<Obj>).first;
      await tester.ensureVisible(card);
      await tester.pumpAndSettle();
      final start = tester.getCenter(card);
      final gesture = await tester.startGesture(start);
      await tester.pump(const Duration(milliseconds: 650));
      await gesture.moveTo(Offset(365, start.dy));
      await tester.pump(const Duration(milliseconds: 250));
      await gesture.up();
      await tester.pumpAndSettle();
      expect(writes, 1);
      expect(savedStage, 2);
      expect(tester.takeException(), isNull);
    },
  );
  testWidgets('five main destinations switch to clients and embedded review', (
    tester,
  ) async {
    await show(tester, const NativeShell());
    final bar = find.byType(NavigationBar);
    expect(find.byType(NavigationDestination), findsNWidgets(5));
    for (final title in [
      'Dashboard',
      'Find Leads',
      'Clients',
      'Follow-ups',
      'Review',
    ]) {
      expect(
        find.descendant(of: bar, matching: find.text(title)),
        findsOneWidget,
      );
    }
    expect(find.descendant(of: bar, matching: find.text('More')), findsNothing);
    await tester.tap(find.descendant(of: bar, matching: find.text('Clients')));
    await tester.pumpAndSettle();
    expect(find.text('Your clients'), findsOneWidget);
    await tester.tap(find.descendant(of: bar, matching: find.text('Review')));
    await tester.pumpAndSettle();
    expect(find.text('Review before action'), findsOneWidget);
    expect(find.byType(Scaffold), findsOneWidget);
    expect(tester.takeException(), isNull);
  });
  testWidgets('find leads groups search map daily and saved options', (
    tester,
  ) async {
    await show(tester, const FindLeadsScreen(), standalone: false);
    for (final title in ['Search', 'Map', 'Daily leads', 'Saved businesses']) {
      expect(find.widgetWithText(ChoiceChip, title), findsOneWidget);
    }
    await tester.tap(find.widgetWithText(ChoiceChip, 'Daily leads'));
    await tester.pumpAndSettle();
    expect(
      tester.widget<DiscoveryScreen>(find.byType(DiscoveryScreen)).mode,
      'daily',
    );
    expect(tester.takeException(), isNull);
  });
  testWidgets(
    'unverified website opportunity uses words while confirmed scores remain visible',
    (tester) async {
      final daily = obj(payload('/api/scheduled-leads'));
      daily['items'] = [
        for (final pair in [
          ('Unverified Test Stay', 45, 'Low'),
          ('Qualified Test Stay', 80, 'High'),
        ])
          {
            'business': {
              'id': pair.$1,
              'name': pair.$1,
              'category': 'hotel',
              'city': 'Alappuzha',
            },
            'recommended': {
              'service': 'Website',
              'score': pair.$2,
              'confidence': pair.$3,
              'evidence': ['No website recorded.'],
            },
          },
      ];
      daily['total'] = 2;
      final a = fixture.setup(
        fixture.FakeHttp(
          (o) async => fixture.json(
            o.path == '/api/scheduled-leads' ? daily : payload(o.path),
          ),
        ),
        fixture.MemoryVault(),
        initial: fixture.session(),
      );
      a.ready = true;
      await show(
        tester,
        const DiscoveryScreen(mode: 'daily'),
        standalone: false,
        client: a,
      );
      await tester.pumpAndSettle();
      expect(find.text(potentialOpportunityLabel), findsOneWidget);
      expect(find.text('45 pts'), findsNothing);
      expect(find.text('80 pts'), findsOneWidget);
      expect(tester.takeException(), isNull);
    },
  );
  final pages = <String, Widget>{
    'login': const LoginScreen(),
    'company': const CompanyScreen(),
    'shell': const NativeShell(),
    'overview': const OverviewPage(),
    'sales': const SalesDeskPage(),
    'proposal': const SalesDraftPage('client-1', 'Mobile Test Clinic'),
    'assistant': const AssistantPage(),
    'reviews': const ReviewPage(),
    'review detail': const ReviewDetail('draft-1'),
    'knowledge': const KnowledgePage(),
    'workbench': const WorkbenchPage(),
    'record changes': const RecordChangePage('client-1'),
    'qualification': const QualificationPage(),
    'client detail': const LeadDetail('client-1'),
    'imports': const ImportExportPage(),
    'insights': const InsightsPage(),
    'reports': const ReportsPage(),
    'history': const RecordsPage('searches'),
    'activity': const RecordsPage('activity'),
    'admin': const AdminPage(),
    'training': const TrainingPage(),
    'settings': const SettingsScreen(),
  };
  for (final e in pages.entries) {
    testWidgets(
      'native ${e.key} renders at phone width without layout exceptions',
      (tester) async {
        await show(tester, e.value);
        expect(tester.takeException(), isNull);
      },
    );
  }
  for (final e in <String, Widget>{
    'pipeline': const PipelineScreen(),
    'daily': const DiscoveryScreen(mode: 'daily'),
    'discovery': const DiscoveryScreen(),
    'map': const DiscoveryScreen(mode: 'map'),
    'followups': const FollowupsScreen(),
    'more': const MoreScreen(),
    'find leads hub': const FindLeadsScreen(),
  }.entries) {
    testWidgets('native ${e.key} list renders without overflow', (
      tester,
    ) async {
      await show(tester, e.value, standalone: false);
      expect(tester.takeException(), isNull);
    });
  }
  testWidgets(
    'native client form shows server validation and stays open after failed save',
    (tester) async {
      await show(tester, const ImportExportPage());
      await editFormTest(tester);
    },
  );
  testWidgets('company users cannot use the main admin company switch', (
    tester,
  ) async {
    final a = fixture.setup(
      fixture.FakeHttp((o) async => fixture.json({})),
      fixture.MemoryVault(),
    );
    await a.selectCompany('emblingo');
    expect(a.company, 'neoriz');
    await a.chooseWorkspace();
    expect(a.company, 'neoriz');
  });
  testWidgets('revocation returns a nested app page to native sign-in', (
    tester,
  ) async {
    final a = api();
    await show(tester, FinderApp(api: a));
    final navigator = tester.state<NavigatorState>(
      find.byType(Navigator).first,
    );
    navigator.push(
      MaterialPageRoute<void>(
        builder: (_) =>
            const DetailPage('Protected detail', Text('Private record')),
      ),
    );
    await tester.pumpAndSettle();
    expect(find.text('Private record'), findsOneWidget);
    await a.expire();
    await tester.pumpAndSettle();
    expect(find.text('Private record'), findsNothing);
    expect(find.text('Welcome back'), findsOneWidget);
  });
}

Future<void> editFormTest(WidgetTester tester) async {
  final context = tester.element(find.text('Bring your clients along'));
  final future = editForm(
    context,
    'Test native form',
    [F('name', 'Business name', required: true)],
    save: (v) async {
      throw ApiFailure('The server rejected this test row.');
    },
  );
  await tester.pumpAndSettle();
  await tester.enterText(find.byType(TextFormField).last, 'Example clinic');
  await tester.tap(find.widgetWithText(FilledButton, 'Save'));
  await tester.pumpAndSettle();
  expect(find.text('The server rejected this test row.'), findsOneWidget);
  expect(find.text('Test native form'), findsOneWidget);
  Navigator.pop(tester.element(find.text('Test native form')));
  await tester.pumpAndSettle();
  await future;
}
