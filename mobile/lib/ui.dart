import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'core.dart';

const teal = Color(0xff126b5b), gold = Color(0xffd1a557);
ThemeData appTheme(bool dark) {
  final scheme = ColorScheme.fromSeed(
    seedColor: teal,
    brightness: dark ? Brightness.dark : Brightness.light,
  );
  return ThemeData(
    useMaterial3: true,
    colorScheme: scheme,
    scaffoldBackgroundColor: dark
        ? const Color(0xff101a1b)
        : const Color(0xfff3f6f3),
    appBarTheme: const AppBarTheme(
      centerTitle: false,
      scrolledUnderElevation: 0,
    ),
    cardTheme: CardThemeData(
      elevation: 0,
      margin: const EdgeInsets.only(bottom: 14),
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(22)),
    ),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      border: OutlineInputBorder(
        borderRadius: BorderRadius.circular(15),
        borderSide: BorderSide.none,
      ),
      contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 15),
    ),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(
        minimumSize: const Size(48, 50),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
      ),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(
        minimumSize: const Size(48, 48),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
      ),
    ),
    navigationBarTheme: NavigationBarThemeData(
      labelTextStyle: const WidgetStatePropertyAll(
        TextStyle(fontSize: 11, fontWeight: FontWeight.w600),
      ),
      indicatorColor: scheme.primaryContainer,
    ),
  );
}

class Panel extends StatelessWidget {
  const Panel({super.key, required this.child, this.padding = 18});
  final Widget child;
  final double padding;
  @override
  Widget build(BuildContext context) => Card(
    child: Padding(padding: EdgeInsets.all(padding), child: child),
  );
}

class PageTitle extends StatelessWidget {
  const PageTitle(this.title, this.subtitle, {super.key, this.trailing});
  final String title, subtitle;
  final Widget? trailing;
  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(bottom: 20),
    child: Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                title,
                style: Theme.of(context).textTheme.headlineSmall?.copyWith(
                  fontWeight: FontWeight.w800,
                  letterSpacing: -.8,
                ),
              ),
              const SizedBox(height: 6),
              Text(
                subtitle,
                style: Theme.of(context).textTheme.bodyMedium?.copyWith(
                  color: Theme.of(context).colorScheme.onSurfaceVariant,
                ),
              ),
            ],
          ),
        ),
        ?trailing,
      ],
    ),
  );
}

class Empty extends StatelessWidget {
  const Empty(this.title, this.body, {super.key, this.action});
  final String title, body;
  final Widget? action;
  @override
  Widget build(BuildContext context) => Panel(
    child: SizedBox(
      width: double.infinity,
      child: Column(
        children: [
          const SizedBox(height: 20),
          Icon(
            Icons.inbox_outlined,
            size: 48,
            color: Theme.of(context).colorScheme.primary,
          ),
          const SizedBox(height: 14),
          Text(title, style: Theme.of(context).textTheme.titleMedium),
          const SizedBox(height: 8),
          Text(body, textAlign: TextAlign.center),
          if (action != null) ...[const SizedBox(height: 16), action!],
          const SizedBox(height: 20),
        ],
      ),
    ),
  );
}

class Note extends StatelessWidget {
  const Note(this.message, {super.key, this.error = false});
  final String message;
  final bool error;
  @override
  Widget build(BuildContext context) => Container(
    width: double.infinity,
    margin: const EdgeInsets.only(bottom: 12),
    padding: const EdgeInsets.all(14),
    decoration: BoxDecoration(
      color: error
          ? Theme.of(context).colorScheme.errorContainer
          : Theme.of(context).colorScheme.secondaryContainer,
      borderRadius: BorderRadius.circular(14),
    ),
    child: Text(
      message,
      style: TextStyle(
        color: error ? Theme.of(context).colorScheme.onErrorContainer : null,
      ),
    ),
  );
}

class ChipLabel extends StatelessWidget {
  const ChipLabel(this.value, {super.key, this.color});
  final String value;
  final Color? color;
  @override
  Widget build(BuildContext context) => Container(
    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
    decoration: BoxDecoration(
      color: (color ?? Theme.of(context).colorScheme.primary).withValues(
        alpha: .12,
      ),
      borderRadius: BorderRadius.circular(20),
    ),
    child: Text(
      value,
      style: TextStyle(
        fontSize: 12,
        fontWeight: FontWeight.w700,
        color: color ?? Theme.of(context).colorScheme.primary,
      ),
    ),
  );
}

class ActionButton extends StatefulWidget {
  const ActionButton(
    this.title,
    this.action, {
    super.key,
    this.icon = Icons.arrow_forward_rounded,
    this.tonal = false,
    this.enabled = true,
  });
  final String title;
  final Future<void> Function() action;
  final IconData icon;
  final bool tonal, enabled;
  @override
  State<ActionButton> createState() => _ActionButtonState();
}

class _ActionButtonState extends State<ActionButton> {
  bool busy = false;
  String? error;
  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    mainAxisSize: MainAxisSize.min,
    children: [
      if (error != null) Note(error!, error: true),
      widget.tonal
          ? OutlinedButton.icon(
              onPressed: busy || !widget.enabled ? null : run,
              icon: busy
                  ? const SizedBox(
                      width: 18,
                      height: 18,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : Icon(widget.icon, size: 19),
              label: Text(widget.title),
            )
          : FilledButton.icon(
              onPressed: busy || !widget.enabled ? null : run,
              icon: busy
                  ? const SizedBox(
                      width: 18,
                      height: 18,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : Icon(widget.icon, size: 19),
              label: Text(busy ? 'Please wait…' : widget.title),
            ),
    ],
  );
  Future<void> run() async {
    setState(() {
      busy = true;
      error = null;
    });
    try {
      await widget.action();
    } catch (e) {
      if (mounted) setState(() => error = e.toString());
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }
}

/// Opens the system dialer without placing a call or changing CRM records.
class QuickCallButton extends StatelessWidget {
  const QuickCallButton(this.phone, {super.key});
  final dynamic phone;

  static String? dialNumber(dynamic value) {
    final raw = text(value).trim();
    if (!RegExp(r'^\+?[0-9\s().-]+$').hasMatch(raw)) return null;
    final number = raw.replaceAll(RegExp(r'[\s().-]'), '');
    final digits = number.replaceAll('+', '');
    return digits.length >= 7 && digits.length <= 15 ? number : null;
  }

  @override
  Widget build(BuildContext context) {
    final number = dialNumber(phone);
    if (number == null) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.only(top: 10),
      child: ActionButton(
        'Call now',
        () => AppScope.of(context).open('tel:$number'),
        icon: Icons.call_outlined,
        tonal: true,
      ),
    );
  }
}

class ApiView extends StatefulWidget {
  const ApiView({
    super.key,
    required this.path,
    required this.builder,
    this.query,
    this.cache = true,
  });
  final String path;
  final Obj? query;
  final bool cache;
  final Widget Function(dynamic data, Future<void> Function() refresh) builder;
  @override
  State<ApiView> createState() => _ApiViewState();
}

class _ApiViewState extends State<ApiView> {
  String signature = '';
  dynamic data;
  String? error, saved;
  bool loading = true;
  int request = 0;
  Api? api;
  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    final a = AppScope.of(context);
    final s = '${a.scope}:${a.revision}:${widget.path}:${widget.query}';
    api = a;
    if (s != signature) {
      signature = s;
      load();
    }
  }

  @override
  void didUpdateWidget(ApiView old) {
    super.didUpdateWidget(old);
    if (old.path != widget.path ||
        old.query.toString() != widget.query.toString()) {
      data = null;
      load();
    }
  }

  Future<void> load() async {
    final tick = ++request;
    final a = api;
    if (a == null) return;
    if (mounted) {
      setState(() {
        loading = true;
        error = null;
        saved = null;
      });
    }
    try {
      final result = await a.call(
        widget.path,
        query: widget.query,
        cache: widget.cache,
      );
      if (mounted && tick == request) setState(() => data = result);
    } catch (e) {
      if (!mounted || tick != request) return;
      Obj? cached;
      if (widget.cache && e is ApiFailure && e.network) {
        try {
          cached = await a.cached(widget.path, widget.query);
        } catch (_) {}
      }
      if (mounted && tick == request) {
        setState(() {
          error = e.toString();
          if (cached != null) {
            data = cached['data'];
            saved = date(cached['savedAt']);
          }
        });
      }
    } finally {
      if (mounted && tick == request) setState(() => loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    if (loading && data == null) {
      return const Padding(
        padding: EdgeInsets.all(48),
        child: Center(child: CircularProgressIndicator()),
      );
    }
    if (error != null && data == null) {
      return Empty(
        'Could not load this screen',
        error!,
        action: OutlinedButton.icon(
          onPressed: load,
          icon: const Icon(Icons.refresh),
          label: const Text('Try again'),
        ),
      );
    }
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (loading) const LinearProgressIndicator(minHeight: 2),
        if (saved != null)
          Note(
            'Offline snapshot • Saved $saved. Reconnect and refresh before making changes.',
          ),
        if (error != null && saved == null) Note(error!, error: true),
        if (data != null) widget.builder(data, load),
      ],
    );
  }
}

class F {
  F(
    this.key,
    this.title, {
    this.value = '',
    this.required = false,
    this.lines = 1,
    this.options,
    this.numeric = false,
    this.dateTime = false,
    this.dateOnly = false,
    this.secret = false,
    this.min = 0,
  });
  final String key, title;
  final String value;
  final bool required, numeric, dateTime, dateOnly, secret;
  final int lines, min;
  final List<String>? options;
}

Future<Obj?> editForm(
  BuildContext context,
  String title,
  List<F> fields, {
  String submit = 'Save',
  Future<void> Function(Obj)? save,
  Widget? heading,
}) {
  return showModalBottomSheet<Obj>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    showDragHandle: true,
    builder: (_) => NativeForm(
      title: title,
      fields: fields,
      submit: submit,
      save: save,
      heading: heading,
    ),
  );
}

class NativeForm extends StatefulWidget {
  const NativeForm({
    super.key,
    required this.title,
    required this.fields,
    required this.submit,
    this.save,
    this.heading,
  });
  final String title, submit;
  final List<F> fields;
  final Future<void> Function(Obj)? save;
  final Widget? heading;
  @override
  State<NativeForm> createState() => _NativeFormState();
}

class _NativeFormState extends State<NativeForm> {
  final key = GlobalKey<FormState>();
  late Map<String, TextEditingController> controllers;
  @override
  void initState() {
    super.initState();
    controllers = {
      for (final f in widget.fields)
        f.key: TextEditingController(text: f.value),
    };
  }

  @override
  void dispose() {
    for (final c in controllers.values) {
      c.dispose();
    }
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Padding(
    padding: EdgeInsets.only(
      left: 20,
      right: 20,
      bottom: MediaQuery.viewInsetsOf(context).bottom + 20,
    ),
    child: SingleChildScrollView(
      child: Form(
        key: key,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              widget.title,
              style: Theme.of(
                context,
              ).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.bold),
            ),
            const SizedBox(height: 16),
            if (widget.heading != null) widget.heading!,
            ...widget.fields.map(
              (f) => Padding(
                padding: const EdgeInsets.only(bottom: 14),
                child: f.options != null
                    ? DropdownButtonFormField<String>(
                        initialValue:
                            f.options!.contains(controllers[f.key]!.text)
                            ? controllers[f.key]!.text
                            : f.options!.first,
                        isExpanded: true,
                        decoration: InputDecoration(labelText: f.title),
                        items: f.options!
                            .map(
                              (o) => DropdownMenuItem(
                                value: o,
                                child: Text(o, overflow: TextOverflow.ellipsis),
                              ),
                            )
                            .toList(),
                        onChanged: (v) => controllers[f.key]!.text = v ?? '',
                      )
                    : TextFormField(
                        key: f.dateTime || f.dateOnly
                            ? ValueKey('${f.key}:${controllers[f.key]!.text}')
                            : null,
                        controller: f.dateTime || f.dateOnly
                            ? null
                            : controllers[f.key],
                        initialValue: f.dateTime || f.dateOnly
                            ? (controllers[f.key]!.text.isEmpty
                                  ? ''
                                  : date(controllers[f.key]!.text))
                            : null,
                        obscureText: f.secret,
                        minLines: f.lines > 1 ? f.lines : null,
                        maxLines: f.secret
                            ? 1
                            : f.lines > 1
                            ? f.lines + 2
                            : 1,
                        readOnly: f.dateTime || f.dateOnly,
                        keyboardType: f.numeric
                            ? const TextInputType.numberWithOptions(
                                decimal: true,
                                signed: true,
                              )
                            : f.lines > 1
                            ? TextInputType.multiline
                            : TextInputType.text,
                        decoration: InputDecoration(
                          labelText: f.title,
                          suffixIcon: f.dateTime || f.dateOnly
                              ? IconButton(
                                  icon: const Icon(Icons.clear),
                                  onPressed: () => setState(
                                    () => controllers[f.key]!.clear(),
                                  ),
                                )
                              : null,
                        ),
                        onTap: f.dateTime || f.dateOnly
                            ? () async {
                                final initial =
                                    DateTime.tryParse(
                                      controllers[f.key]!.text,
                                    )?.toLocal() ??
                                    DateTime.now();
                                final d = await showDatePicker(
                                  context: context,
                                  initialDate: initial,
                                  firstDate: DateTime(2000),
                                  lastDate: DateTime(2100),
                                );
                                if (d == null || !context.mounted) return;
                                TimeOfDay? t;
                                if (f.dateTime) {
                                  t = await showTimePicker(
                                    context: context,
                                    initialTime: TimeOfDay.fromDateTime(
                                      initial,
                                    ),
                                  );
                                  if (t == null) return;
                                }
                                if (!mounted) return;
                                controllers[f.key]!.text = DateTime(
                                  d.year,
                                  d.month,
                                  d.day,
                                  t?.hour ?? 0,
                                  t?.minute ?? 0,
                                ).toUtc().toIso8601String();
                                setState(() {});
                              }
                            : null,
                        validator: (v) {
                          if (f.dateTime || f.dateOnly) {
                            v = controllers[f.key]!.text;
                          }
                          if (f.required && (v ?? '').trim().isEmpty) {
                            return 'Enter ${f.title.toLowerCase()}';
                          }
                          if ((v ?? '').isNotEmpty &&
                              v!.trim().length < f.min) {
                            return 'Use at least ${f.min} characters';
                          }
                          if (f.numeric &&
                              (v ?? '').isNotEmpty &&
                              num.tryParse(v!) == null) {
                            return 'Enter a number';
                          }
                          return null;
                        },
                      ),
              ),
            ),
            ActionButton(widget.submit, () async {
              if (!key.currentState!.validate()) return;
              final values = <String, dynamic>{
                for (final e in controllers.entries) e.key: e.value.text.trim(),
              };
              if (widget.save != null) await widget.save!(values);
              if (context.mounted) Navigator.pop(context, values);
            }, icon: Icons.check),
          ],
        ),
      ),
    ),
  );
}

class Stats extends StatelessWidget {
  const Stats(this.values, {super.key});
  final Map<String, dynamic> values;
  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, c) => Wrap(
      spacing: 12,
      runSpacing: 0,
      children: values.entries
          .map(
            (e) => SizedBox(
              width: (c.maxWidth - 12) / 2,
              child: Panel(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(label(e.key), maxLines: 2),
                    const SizedBox(height: 10),
                    Text(
                      text(e.value, '—'),
                      style: Theme.of(context).textTheme.headlineMedium
                          ?.copyWith(fontWeight: FontWeight.w800),
                    ),
                  ],
                ),
              ),
            ),
          )
          .toList(),
    ),
  );
}

class InfoBlocks extends StatelessWidget {
  const InfoBlocks(this.data, {super.key});
  final dynamic data;
  @override
  Widget build(BuildContext context) {
    if (data == null) return const Text('Not recorded');
    if (data is List) {
      return Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: (data as List)
            .map(
              (v) => Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: InfoBlocks(v),
              ),
            )
            .toList(),
      );
    }
    if (data is Map) {
      return Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: obj(data).entries
            .where(
              (e) =>
                  ![
                    'id',
                    'leadId',
                    'companySlug',
                    'createdById',
                    'reviewedById',
                    'performedByUserId',
                    'knowledgeVersions',
                    'payloadJson',
                    'sourcesJson',
                  ].contains(e.key) &&
                  e.value != null,
            )
            .map(
              (e) => Padding(
                padding: const EdgeInsets.only(bottom: 12),
                child: e.value is Map || e.value is List
                    ? ExpansionTile(
                        tilePadding: EdgeInsets.zero,
                        title: Text(label(e.key)),
                        children: [InfoBlocks(e.value)],
                      )
                    : Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            label(e.key),
                            style: Theme.of(context).textTheme.labelMedium
                                ?.copyWith(
                                  color: Theme.of(context).colorScheme.primary,
                                ),
                          ),
                          const SizedBox(height: 3),
                          SelectableText(
                            e.value is bool
                                ? e.value == true
                                      ? 'Yes'
                                      : 'No'
                                : text(e.value),
                          ),
                        ],
                      ),
              ),
            )
            .toList(),
      );
    }
    return SelectableText(text(data));
  }
}

class DetailPage extends StatelessWidget {
  const DetailPage(this.title, this.child, {super.key});
  final String title;
  final Widget child;
  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(title)),
    body: SafeArea(
      child: SingleChildScrollView(
        padding: const EdgeInsets.all(18),
        child: child,
      ),
    ),
  );
}

class Consent extends StatelessWidget {
  const Consent(this.value, this.onChanged, {super.key});
  final bool value;
  final ValueChanged<bool> onChanged;
  @override
  Widget build(BuildContext context) => CheckboxListTile(
    contentPadding: EdgeInsets.zero,
    value: value,
    onChanged: (v) => onChanged(v ?? false),
    title: const Text('Optional Gemini assistance'),
    subtitle: const Text(
      'Send selected CRM facts and entered text to Google Gemini. Usage may incur charges. Outputs remain drafts for review.',
    ),
  );
}

class CopyText extends StatelessWidget {
  const CopyText(this.value, {super.key});
  final String value;
  @override
  Widget build(BuildContext context) => TextButton.icon(
    onPressed: () async {
      await Clipboard.setData(ClipboardData(text: value));
      if (context.mounted) toast(context, 'Copied');
    },
    icon: const Icon(Icons.copy, size: 18),
    label: const Text('Copy'),
  );
}
