import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';
import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:aio_finder/core.dart';

class MemoryVault implements Vault {
  final values = <String, String>{};
  @override
  Future<String?> read(String key) async => values[key];
  @override
  Future<void> write(String key, String value) async {
    values[key] = value;
  }

  @override
  Future<void> delete(String key) async {
    values.remove(key);
  }
}

class FakeHttp implements HttpClientAdapter {
  FakeHttp(this.respond);
  final Future<ResponseBody> Function(RequestOptions) respond;
  @override
  Future<ResponseBody> fetch(
    RequestOptions o,
    Stream<Uint8List>? body,
    Future<void>? cancel,
  ) => respond(o);
  @override
  void close({bool force = false}) {}
}

String jwt(int seconds) =>
    'header.${base64Url.encode(utf8.encode(jsonEncode({'exp': DateTime.now().millisecondsSinceEpoch ~/ 1000 + seconds}))).replaceAll('=', '')}.signature';
Obj session({String token = '', String company = 'neoriz'}) => {
  'id': 'user-1',
  'role': 'User',
  'companySlug': company,
  'accessToken': token.isEmpty ? jwt(3600) : token,
  'refreshToken': 'refresh-original',
  'firstName': 'Team',
  'email': 'test@example.invalid',
};
ResponseBody json(dynamic value, [int code = 200]) => ResponseBody.fromString(
  jsonEncode(value),
  code,
  headers: {
    Headers.contentTypeHeader: ['application/json'],
  },
);
Api setup(FakeHttp fake, MemoryVault vault, {Obj? initial}) {
  final dio = Dio(BaseOptions(baseUrl: origin));
  dio.httpClientAdapter = fake;
  return Api(transport: dio, storage: vault)
    ..session = initial ?? session()
    ..company = 'neoriz';
}

void main() {
  test(
    'company switching during refresh preserves the rotated pair for the same user',
    () async {
      final vault = MemoryVault();
      final started = Completer<void>(), release = Completer<void>();
      final api = setup(
        FakeHttp((o) async {
          started.complete();
          await release.future;
          return json({
            ...session(),
            'role': 'Admin',
            'companySlug': null,
            'refreshToken': 'new-valid-pair',
          });
        }),
        vault,
        initial: {
          ...session(token: jwt(-1)),
          'role': 'Admin',
          'companySlug': null,
        },
      );
      final refresh = api.ensureSession();
      await started.future;
      await api.selectCompany('emblingo');
      release.complete();
      await refresh;
      expect(api.company, 'emblingo');
      expect(api.session!['refreshToken'], 'new-valid-pair');
      expect(expiresSoon(api.session!['accessToken']), false);
      expect(
        obj(jsonDecode(vault.values['native-session-v2']!))['company'],
        'emblingo',
      );
    },
  );

  test(
    'a workspace switch during a 401 refresh never replays an old write',
    () async {
      final vault = MemoryVault();
      final started = Completer<void>(), release = Completer<void>();
      int attempts = 0;
      final api = setup(
        FakeHttp((o) async {
          if (o.path == '/api/auth/refresh') {
            started.complete();
            await release.future;
            return json({...session(), 'role': 'Admin', 'companySlug': null});
          }
          attempts++;
          return json({'message': 'expired'}, 401);
        }),
        vault,
        initial: {...session(), 'role': 'Admin', 'companySlug': null},
      );
      final pending = api.call(
        '/api/lead/manual',
        method: 'POST',
        data: {'name': 'Old company'},
      );
      final check = expectLater(pending, throwsA(isA<ApiFailure>()));
      await started.future;
      await api.selectCompany('emblingo');
      release.complete();
      await check;
      expect(attempts, 1);
    },
  );

  test(
    'expiry checks allow healthy tokens and detect malformed/near-expiry tokens',
    () {
      expect(expiresSoon(jwt(3600)), false);
      expect(expiresSoon(jwt(10)), true);
      expect(expiresSoon('invalid'), true);
    },
  );
  test(
    'concurrent expired-token requests share a single refresh and save the pair atomically',
    () async {
      final vault = MemoryVault();
      int refreshes = 0;
      final seen = <String>[];
      final api = setup(
        FakeHttp((o) async {
          if (o.path == '/api/auth/refresh') {
            refreshes++;
            await Future<void>.delayed(const Duration(milliseconds: 20));
            return json({
              ...session(token: jwt(7200)),
              'refreshToken': 'rotated-pair',
            });
          }
          seen.add(o.headers['Authorization'].toString());
          return json({'ok': true});
        }),
        vault,
        initial: session(token: jwt(-10)),
      );
      await Future.wait([
        api.call('/one'),
        api.call('/two'),
        api.call('/three'),
      ]);
      expect(refreshes, 1);
      expect(seen.toSet().length, 1);
      final saved = obj(jsonDecode(vault.values['native-session-v2']!));
      expect(obj(saved['session'])['refreshToken'], 'rotated-pair');
    },
  );
  test(
    'network failure preserves authentication and uses company-scoped cached reads',
    () async {
      final vault = MemoryVault();
      bool online = true;
      final api = setup(
        FakeHttp((o) async {
          if (!online) {
            throw DioException(
              requestOptions: o,
              type: DioExceptionType.connectionError,
            );
          }
          return json({
            'items': [
              {'name': 'Neoriz client'},
            ],
          });
        }),
        vault,
      );
      await api.call('/api/lead');
      online = false;
      await expectLater(
        api.call('/api/lead'),
        throwsA(isA<ApiFailure>().having((e) => e.network, 'network', true)),
      );
      expect(api.signedIn, true);
      expect(api.offline, true);
      expect(
        obj((await api.cached('/api/lead', null))?['data'])['items'],
        isNotEmpty,
      );
      api.session = {...api.session!, 'role': 'Admin', 'companySlug': null};
      await api.selectCompany('emblingo');
      expect(await api.cached('/api/lead', null), isNull);
    },
  );
  test(
    '401 refresh rejection signs out; transient refresh network errors do not',
    () async {
      for (final rejection in [true, false]) {
        final vault = MemoryVault();
        final api = setup(
          FakeHttp((o) async {
            if (rejection) return json({'message': 'revoked'}, 401);
            throw DioException(
              requestOptions: o,
              type: DioExceptionType.connectionError,
            );
          }),
          vault,
          initial: session(token: jwt(-1)),
        );
        await expectLater(api.ensureSession(), throwsA(isA<ApiFailure>()));
        expect(api.signedIn, !rejection);
      }
    },
  );
  test(
    'a failed write is not automatically retried or shown as successful',
    () async {
      final vault = MemoryVault();
      int attempts = 0;
      final api = setup(
        FakeHttp((o) async {
          attempts++;
          throw DioException(
            requestOptions: o,
            type: DioExceptionType.connectionError,
          );
        }),
        vault,
      );
      await expectLater(
        api.call('/api/lead/manual', method: 'POST', data: {'name': 'Test'}),
        throwsA(isA<ApiFailure>()),
      );
      expect(attempts, 1);
      expect(api.revision, 0);
    },
  );
  test(
    'changing company while refresh is pending prevents the old write',
    () async {
      final vault = MemoryVault();
      final started = Completer<void>(), release = Completer<void>();
      int writes = 0;
      final api = setup(
        FakeHttp((o) async {
          if (o.path == '/api/auth/refresh') {
            started.complete();
            await release.future;
            return json(session(token: jwt(3600), company: ''));
          }
          writes++;
          return json({});
        }),
        vault,
        initial: {
          ...session(token: jwt(-10)),
          'role': 'Admin',
          'companySlug': null,
        },
      );
      final pending = api.call(
        '/api/lead/manual',
        method: 'POST',
        data: {'name': 'Old workspace'},
      );
      final check = expectLater(pending, throwsA(isA<ApiFailure>()));
      await started.future;
      await api.selectCompany('emblingo');
      release.complete();
      await check;
      expect(writes, 0);
    },
  );
  test(
    'offline restore presents the saved session without waiting for the network',
    () async {
      final vault = MemoryVault();
      vault.values['native-session-v2'] = jsonEncode({
        'session': session(),
        'company': 'neoriz',
        'dark': true,
      });
      final api = setup(
        FakeHttp((o) async {
          throw DioException(
            requestOptions: o,
            type: DioExceptionType.connectionError,
          );
        }),
        vault,
      );
      await api.initialize();
      expect(api.ready, true);
      expect(api.signedIn, true);
      expect(api.company, 'neoriz');
      expect(api.dark, true);
      await Future<void>.delayed(const Duration(milliseconds: 1500));
      expect(api.signedIn, true);
    },
  );
}
