import 'dart:async';
import 'dart:convert';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:intl/intl.dart';

typedef Obj = Map<String, dynamic>;
Obj obj(dynamic v) => v is Map ? Map<String, dynamic>.from(v) : {};
List<Obj> rows(dynamic v) =>
    v is List ? v.whereType<Map>().map((e) => obj(e)).toList() : [];
String text(dynamic v, [String fallback = '']) =>
    v == null ? fallback : v.toString();
const potentialOpportunityLabel = 'Potential opportunity — needs verification';
bool isPotentialOpportunity(Obj opportunity) =>
    opportunity['service'] == 'Website' &&
    opportunity['score'] == 45 &&
    text(opportunity['confidence']).toLowerCase() == 'low';
String opportunityScoreText(Obj opportunity) =>
    isPotentialOpportunity(opportunity)
    ? potentialOpportunityLabel
    : '${opportunity['score']} points • ${opportunity['confidence']} confidence';
Obj presentedOpportunity(Obj opportunity) => isPotentialOpportunity(opportunity)
    ? {
        for (final entry in opportunity.entries)
          if (entry.key != 'score' && entry.key != 'confidence')
            entry.key: entry.value,
        'status': potentialOpportunityLabel,
      }
    : opportunity;
String label(String v) => v
    .replaceAllMapped(RegExp(r'([a-z])([A-Z])'), (m) => '${m[1]} ${m[2]}')
    .replaceAll('-', ' ');
String date(dynamic v) {
  final d = DateTime.tryParse(text(v));
  return d == null
      ? 'Not set'
      : DateFormat('d MMM y, h:mm a').format(d.toLocal());
}

const stages = [
  'All stages',
  'New Lead',
  'Contacted',
  'Follow Up',
  'Meeting Scheduled',
  'Proposal Sent',
  'Negotiation',
  'Won',
  'Lost',
];
const services = [
  'Any',
  'Website',
  'WebsiteRedesign',
  'WhatsAppAutomation',
  'RestaurantPOS',
  'CustomSoftware',
  'MobileApp',
];
const agencyServices = [
  'Website Development',
  'Website Redesign & SSL/Mobile Fix',
  'WhatsApp Automation',
  'Restaurant POS',
  'Custom Software',
  'Mobile App',
];
const device = MethodChannel('com.neorizsolutions.aio_finder/device');
const origin = String.fromEnvironment(
  'API_BASE_URL',
  defaultValue: 'https://finder.neorizsolutions.com',
);

class ApiFailure implements Exception {
  final String message;
  final bool network;
  final int? status;
  ApiFailure(this.message, {this.network = false, this.status});
  @override
  String toString() => message;
}

bool expiresSoon(String token, {DateTime? now}) {
  try {
    final data = obj(
      jsonDecode(
        utf8.decode(base64Url.decode(base64Url.normalize(token.split('.')[1]))),
      ),
    );
    return (data['exp'] as num).toInt() <=
        (now ?? DateTime.now()).millisecondsSinceEpoch ~/ 1000 + 90;
  } catch (_) {
    return true;
  }
}

bool networkError(DioException e) => [
  DioExceptionType.connectionError,
  DioExceptionType.connectionTimeout,
  DioExceptionType.receiveTimeout,
  DioExceptionType.sendTimeout,
].contains(e.type);
String errorMessage(dynamic data, int? status) {
  final d = obj(data);
  final details = d['errors'];
  final errors = details is Map
      ? details.values.expand((v) => v is List ? v : [v]).join('\n')
      : details is List
      ? details.join('\n')
      : '';
  if (errors.isNotEmpty) {
    return '${text(d['message'], 'Check the form fields.')}\n$errors';
  }
  return text(
    d['message'] ?? d['detail'] ?? d['title'],
    data is String && data.length < 350
        ? data
        : status == 401
        ? 'Please sign in again.'
        : status == 409
        ? 'This record changed. Refresh before trying again.'
        : status == 429
        ? 'Too many requests. Please wait before retrying.'
        : 'The server could not complete the request.',
  );
}

abstract class Vault {
  Future<String?> read(String key);
  Future<void> write(String key, String value);
  Future<void> delete(String key);
}

class SecureVault implements Vault {
  final storage = const FlutterSecureStorage();
  @override
  Future<String?> read(String key) => storage.read(key: key);
  @override
  Future<void> write(String key, String value) =>
      storage.write(key: key, value: value);
  @override
  Future<void> delete(String key) => storage.delete(key: key);
}

class Api extends ChangeNotifier {
  Api({Dio? transport, Vault? storage})
    : http =
          transport ??
          Dio(
            BaseOptions(
              baseUrl: origin,
              connectTimeout: const Duration(seconds: 20),
              receiveTimeout: const Duration(seconds: 120),
              sendTimeout: const Duration(seconds: 30),
            ),
          ),
      vault = storage ?? SecureVault();
  final Dio http;
  final Vault vault;
  Obj? session;
  String? company;
  bool dark = false;
  bool ready = false;
  bool offline = false;
  int revision = 0;
  int generation = 0;
  Future<void>? _refresh;
  bool get signedIn => session != null;
  bool get admin => session?['role'] == 'Admin';
  bool get mainAdmin => admin && text(session?['companySlug']).isEmpty;
  String get companyName =>
      company == 'emblingo' ? 'Emblingo Technologies' : 'Neoriz Solutions';
  String get scope => '${session?['id']}:$company';
  Future<void> initialize() async {
    try {
      final saved = await vault.read('native-session-v2');
      if (saved != null) {
        final value = obj(jsonDecode(saved));
        session = obj(value['session']);
        if (session!.isEmpty) session = null;
        company = text(value['company']).isEmpty
            ? null
            : text(value['company']);
        dark = value['dark'] == true;
        if (session != null && text(session!['companySlug']).isNotEmpty) {
          company = text(session!['companySlug']);
        }
      }
    } catch (_) {
      session = null;
      company = null;
    }
    ready = true;
    notifyListeners();
    if (session != null) unawaited(_verifyRestored());
  }

  Future<void> _verifyRestored() async {
    final epoch = generation;
    try {
      final profile = obj(await call('/api/auth/me', cache: false));
      if (epoch != generation || session == null) return;
      session = {...session!, ...profile};
      if (text(profile['companySlug']).isNotEmpty) {
        company = text(profile['companySlug']);
      }
      await persist();
      notifyListeners();
    } on ApiFailure catch (e) {
      if (epoch == generation && e.network) {
        offline = true;
        notifyListeners();
      }
    }
  }

  Future<void> persist() async {
    await vault.write(
      'native-session-v2',
      jsonEncode({'session': session, 'company': company, 'dark': dark}),
    );
  }

  Future<void> login(String email, String password) async {
    try {
      final r = await http.post(
        '/api/auth/login',
        data: {'email': email.trim(), 'password': password},
      );
      session = obj(r.data);
      company = text(session!['companySlug']).isEmpty
          ? null
          : text(session!['companySlug']);
      offline = false;
      generation++;
      await persist();
      notifyListeners();
    } on DioException catch (e) {
      throw failure(e);
    }
  }

  Future<void> selectCompany(String value) async {
    if (!['neoriz', 'emblingo'].contains(value)) return;
    if (!mainAdmin && session?['companySlug'] != value) return;
    company = value;
    generation++;
    revision++;
    await persist();
    notifyListeners();
  }

  Future<void> toggleTheme() async {
    dark = !dark;
    await persist();
    notifyListeners();
  }

  Future<void> logout() async {
    final old = session;
    session = null;
    company = null;
    generation++;
    revision++;
    await vault.delete('native-session-v2');
    notifyListeners();
    if (old != null) {
      try {
        await http.post(
          '/api/auth/revoke',
          data: jsonEncode(old['refreshToken']),
          options: Options(
            headers: {
              'Authorization': 'Bearer ${old['accessToken']}',
              'Content-Type': 'application/json',
            },
          ),
        );
      } catch (_) {}
    }
  }

  Future<void> expire() async {
    session = null;
    company = null;
    generation++;
    revision++;
    await vault.delete('native-session-v2');
    notifyListeners();
  }

  ApiFailure failure(DioException e) => networkError(e)
      ? ApiFailure(
          'Could not connect. Check your internet connection and try again.',
          network: true,
        )
      : ApiFailure(
          errorMessage(e.response?.data, e.response?.statusCode),
          status: e.response?.statusCode,
        );
  Future<void> ensureSession({bool force = false}) async {
    if (session == null) throw ApiFailure('Please sign in again.', status: 401);
    if (!force && !expiresSoon(text(session!['accessToken']))) return;
    if (_refresh != null) return _refresh!;
    final running = _renew();
    _refresh = running;
    try {
      await running;
    } finally {
      if (identical(_refresh, running)) _refresh = null;
    }
  }

  Future<void> _renew() async {
    final original = session;
    bool sameSession() =>
        session != null &&
        session!['id'] == original?['id'] &&
        session!['refreshToken'] == original?['refreshToken'];
    try {
      final r = await http.post(
        '/api/auth/refresh',
        data: {
          'accessToken': original!['accessToken'],
          'refreshToken': original['refreshToken'],
        },
      );
      if (!sameSession()) return;
      final previousCompany = company;
      session = obj(r.data);
      if (text(session!['companySlug']).isNotEmpty) {
        company = text(session!['companySlug']);
      }
      if (company != previousCompany) {
        generation++;
        revision++;
      }
      await persist();
      offline = false;
      notifyListeners();
    } on DioException catch (e) {
      if (e.response?.statusCode == 401 || e.response?.statusCode == 403) {
        if (sameSession()) await expire();
      }
      throw failure(e);
    }
  }

  Future<dynamic> call(
    String path, {
    String method = 'GET',
    dynamic data,
    Obj? query,
    bool cache = true,
    ResponseType? type,
    CancelToken? cancel,
  }) async {
    final epoch = generation;
    final scopeAtStart = scope;
    final companyAtStart = company;
    final cacheKey = 'cache-v2:$scopeAtStart:$path:${jsonEncode(query)}';
    try {
      await ensureSession();
      if (epoch != generation) {
        throw ApiFailure("Workspace changed. Retry in the selected workspace.");
      }
      Response<dynamic>? result;
      for (var attempt = 0; attempt < 3; attempt++) {
        if (epoch != generation || scopeAtStart != scope) {
          throw ApiFailure(
            'Workspace changed. Retry in the selected workspace.',
          );
        }
        try {
          result = await http.request(
            path,
            data: data is FormData ? data.clone() : data,
            queryParameters: query,
            cancelToken: cancel,
            options: Options(
              method: method,
              responseType: type,
              headers: {
                'Authorization': 'Bearer ${session?['accessToken']}',
                'X-Company-Id': companyAtStart,
                'Content-Type': data is FormData
                    ? 'multipart/form-data'
                    : 'application/json',
              },
            ),
          );
          break;
        } on DioException catch (e) {
          if (e.response?.statusCode == 401 && attempt == 0) {
            await ensureSession(force: true);
            continue;
          }
          if (networkError(e) &&
              method == 'GET' &&
              !path.startsWith('/api/search/') &&
              path != '/api/location/reverse-geocode' &&
              attempt < 2) {
            await Future<void>.delayed(
              Duration(milliseconds: 400 * (attempt + 1)),
            );
            continue;
          }
          rethrow;
        }
      }
      if (epoch != generation || scopeAtStart != scope) {
        throw ApiFailure('Workspace changed. Reload this screen.');
      }
      if (result == null) throw ApiFailure('Please retry this request.');
      if (offline) {
        offline = false;
        notifyListeners();
      }
      if (method == 'GET' && cache && type == null) {
        final encoded = jsonEncode({
          'savedAt': DateTime.now().toUtc().toIso8601String(),
          'data': result.data,
        });
        if (encoded.length < 250000) await vault.write(cacheKey, encoded);
      }
      if (method != 'GET') {
        revision++;
        notifyListeners();
      }
      return result.data;
    } on DioException catch (e) {
      if (CancelToken.isCancel(e)) throw ApiFailure('Request cancelled.');
      final f = failure(e);
      if (f.status == 401 && epoch == generation) await expire();
      if (f.network && epoch == generation) {
        offline = true;
        notifyListeners();
      }
      if (f.network && method != 'GET') {
        throw ApiFailure(
          'Could not confirm this change. Refresh the record before retrying so it is not submitted twice.',
          network: true,
        );
      }
      throw f;
    } on ApiFailure catch (e) {
      if (e.network && epoch == generation) {
        offline = true;
        notifyListeners();
      }
      rethrow;
    }
  }

  Future<Obj?> cached(String path, Obj? query) async {
    final saved = await vault.read(
      'cache-v2:$scope:$path:${jsonEncode(query)}',
    );
    return saved == null ? null : obj(jsonDecode(saved));
  }

  Future<void> saveBytes(String filename, String mime, List<int> bytes) async {
    try {
      await device.invokeMethod('saveFile', {
        'name': filename,
        'mime': mime,
        'bytes': Uint8List.fromList(bytes),
      });
    } on PlatformException catch (e) {
      throw ApiFailure(e.message ?? 'Could not save this file.');
    }
  }

  Future<void> download(
    String path,
    String filename,
    String mime, {
    Obj? query,
  }) async {
    final bytes = await call(
      path,
      query: query,
      cache: false,
      type: ResponseType.bytes,
    );
    await saveBytes(filename, mime, List<int>.from(bytes));
  }

  Future<void> open(String value) async {
    final uri = Uri.tryParse(value);
    if (uri == null ||
        ![
          'https',
          'http',
          'tel',
          'mailto',
          'whatsapp',
          'geo',
        ].contains(uri.scheme)) {
      throw ApiFailure('This link is not supported.');
    }
    try {
      await device.invokeMethod('openExternal', {'url': value});
    } on PlatformException {
      throw ApiFailure('No installed app can open this link.');
    }
  }

  Future<void> chooseWorkspace() async {
    if (!mainAdmin) return;
    company = null;
    generation++;
    revision++;
    await persist();
    notifyListeners();
  }

  void change() {
    revision++;
    notifyListeners();
  }

  @override
  void dispose() {
    http.close();
    super.dispose();
  }
}

class AppScope extends InheritedNotifier<Api> {
  const AppScope({super.key, required Api api, required super.child})
    : super(notifier: api);
  static Api of(BuildContext context) =>
      context.dependOnInheritedWidgetOfExactType<AppScope>()!.notifier!;
}

void toast(BuildContext context, String value) {
  if (context.mounted) {
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(value)));
  }
}

Future<bool> confirm(BuildContext context, String title, String body) async =>
    await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(title),
        content: Text(body),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(ctx, true),
            child: const Text('Continue'),
          ),
        ],
      ),
    ) ??
    false;
Future<void> launch(BuildContext context, Widget page) async {
  await Navigator.of(
    context,
  ).push(MaterialPageRoute<void>(builder: (_) => page));
}
