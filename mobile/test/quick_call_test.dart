import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:aio_finder/core.dart';
import 'package:aio_finder/crm.dart';
import 'package:aio_finder/ui.dart';
import 'native_screens_test.dart' as screens;

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  testWidgets(
    'quick call opens dialer from card without opening lead details',
    (tester) async {
      final calls = <MethodCall>[];
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(device, (call) async {
            calls.add(call);
            return true;
          });
      addTearDown(
        () => TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
            .setMockMethodCallHandler(device, null),
      );
      var opened = false;
      await screens.show(
        tester,
        LeadTile({
          'id': 'quick-call',
          'status': 1,
          'business': {'name': 'New Clinic', 'phone': '+91 (98470) 22222'},
        }, onTap: () => opened = true),
        standalone: false,
      );
      await tester.tap(find.text('Call now'));
      await tester.pumpAndSettle();
      expect(calls.single.method, 'openExternal');
      expect(calls.single.arguments, {'url': 'tel:+919847022222'});
      expect(opened, false);
      expect(tester.takeException(), isNull);
    },
  );

  testWidgets('missing dialer produces a visible recoverable error', (
    tester,
  ) async {
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(device, (_) async {
          throw PlatformException(code: 'no_app');
        });
    addTearDown(
      () => TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(device, null),
    );
    await screens.show(
      tester,
      const QuickCallButton('09847022222'),
      standalone: false,
    );
    await tester.tap(find.text('Call now'));
    await tester.pumpAndSettle();
    expect(find.textContaining('No installed app'), findsOneWidget);
    expect(tester.takeException(), isNull);
    expect(
      tester.widget<OutlinedButton>(find.byType(OutlinedButton)).onPressed,
      isNotNull,
    );
  });

  testWidgets('email-only or malformed contacts have no call action', (
    tester,
  ) async {
    for (final value in [
      null,
      '',
      'Not available',
      '555',
      '*123#',
      '1234567;9999999',
    ]) {
      await screens.show(tester, QuickCallButton(value), standalone: false);
      expect(find.text('Call now'), findsNothing);
    }
  });
}
