import 'dart:convert';
import 'package:dio/dio.dart';
import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'core.dart';
import 'ui.dart';
import 'sales.dart';
import 'reviews.dart';

class LeadTile extends StatelessWidget {
  const LeadTile(this.lead, {super.key, this.onTap});
  final Obj lead;
  final VoidCallback? onTap;
  @override
  Widget build(BuildContext context) {
    final b = obj(lead['business']);
    final status = (lead['status'] as num?)?.toInt() ?? 1;
    return Panel(
      child: InkWell(
        onTap: onTap ?? () => launch(context, LeadDetail(text(lead['id']))),
        borderRadius: BorderRadius.circular(18),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                CircleAvatar(
                  backgroundColor: Theme.of(
                    context,
                  ).colorScheme.primaryContainer,
                  child: Text(
                    text(b['name'], '?').substring(0, 1).toUpperCase(),
                  ),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Text(
                    text(b['name'], 'Unnamed business'),
                    style: Theme.of(context).textTheme.titleMedium?.copyWith(
                      fontWeight: FontWeight.bold,
                    ),
                  ),
                ),
                const Icon(Icons.chevron_right),
              ],
            ),
            const SizedBox(height: 12),
            Text(
              [
                b['category'],
                b['city'],
              ].where((v) => text(v).isNotEmpty).join(' • '),
            ),
            const SizedBox(height: 10),
            Wrap(
              spacing: 6,
              runSpacing: 6,
              children: [
                ChipLabel(stages[status.clamp(1, 8)]),
                if (text(b['website']).isEmpty)
                  const ChipLabel('No listed website'),
                if (text(lead['reminderDate']).isNotEmpty)
                  ChipLabel(date(lead['reminderDate']), color: gold),
              ],
            ),
            if (text(b['phone'] ?? b['email']).isNotEmpty)
              Padding(
                padding: const EdgeInsets.only(top: 10),
                child: Text(text(b['phone'] ?? b['email'])),
              ),
            QuickCallButton(b['phone']),
          ],
        ),
      ),
    );
  }
}

Future<void> clientEditor(BuildContext context, {Obj? lead}) async {
  final api = AppScope.of(context);
  final b = obj(lead?['business']);
  final stage = (lead?['status'] as num?)?.toInt() ?? 1;
  await editForm(
    context,
    lead == null ? 'Add a client' : 'Edit client details',
    [
      F(
        'name',
        'Business name',
        value: text(b['name']),
        required: true,
        min: 2,
      ),
      F('category', 'Business category', value: text(b['category'])),
      F('phone', 'Phone', value: text(b['phone'])),
      F('email', 'Email', value: text(b['email'])),
      F('website', 'Website URL', value: text(b['website'])),
      F('city', 'City', value: text(b['city'])),
      F('address', 'Address', value: text(b['address']), lines: 2),
      if (lead == null) ...[
        F(
          'status',
          'Pipeline stage',
          value: stages[stage],
          options: stages.sublist(1),
        ),
        F('notes', 'Notes', lines: 3),
        F('tags', 'Tags (semicolon separated)'),
        F('reminderDate', 'Follow-up date and time', dateTime: true),
      ],
    ],
    save: (v) async {
      final data = Map<String, dynamic>.from(v);
      if (lead == null) {
        data['status'] = stages.indexOf(text(v['status']));
        data['reminderDate'] = text(v['reminderDate']).isEmpty
            ? null
            : v['reminderDate'];
      }
      await api.call(
        lead == null ? '/api/lead/manual' : '/api/lead/${lead['id']}/details',
        method: lead == null ? 'POST' : 'PUT',
        data: data,
        cache: false,
      );
    },
  );
}

class PipelineScreen extends StatefulWidget {
  const PipelineScreen({super.key});
  @override
  State<PipelineScreen> createState() => _PipelineState();
}

class _PipelineState extends State<PipelineScreen> {
  int stage = 0, page = 1;
  bool board = false;
  String search = '';
  String? tag;
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    final query = <String, dynamic>{
      'page': page,
      'pageSize': 100,
      if (stage > 0) 'status': stage,
      if (tag != null && tag!.isNotEmpty) 'tag': tag,
    };
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const PageTitle(
          'Your clients',
          'A clear next step for every conversation.',
        ),
        Row(
          children: [
            Expanded(
              child: FilledButton.icon(
                onPressed: () => clientEditor(context),
                icon: const Icon(Icons.add),
                label: const Text('Add client'),
              ),
            ),
            const SizedBox(width: 10),
            IconButton.filledTonal(
              tooltip: board ? 'List view' : 'Board view',
              onPressed: () => setState(() => board = !board),
              icon: Icon(
                board ? Icons.view_agenda_outlined : Icons.view_kanban_outlined,
              ),
            ),
            IconButton.filledTonal(
              tooltip: 'Import and export',
              onPressed: () => launch(context, const ImportExportPage()),
              icon: const Icon(Icons.import_export),
            ),
          ],
        ),
        const SizedBox(height: 14),
        TextField(
          decoration: const InputDecoration(
            hintText: 'Find a business on this page',
            prefixIcon: Icon(Icons.search),
          ),
          onChanged: (v) => setState(() => search = v.toLowerCase()),
        ),
        const SizedBox(height: 10),
        SingleChildScrollView(
          scrollDirection: Axis.horizontal,
          child: Row(
            children: List.generate(
              stages.length,
              (i) => Padding(
                padding: const EdgeInsets.only(right: 8),
                child: ChoiceChip(
                  label: Text(stages[i]),
                  selected: stage == i,
                  onSelected: (_) => setState(() {
                    stage = i;
                    page = 1;
                  }),
                ),
              ),
            ),
          ),
        ),
        const SizedBox(height: 12),
        ApiView(
          path: '/api/lead',
          query: query,
          builder: (data, refresh) {
            final all = rows(data);
            final items = all
                .where(
                  (l) => !{'closedpermanently', 'permanentlyclosed'}.contains(
                    text(
                      obj(l['business'])['businessStatus'],
                    ).toLowerCase().replaceAll(RegExp(r'[^a-z]'), ''),
                  ),
                )
                .where(
                  (l) =>
                      '${obj(l['business'])['name']} ${obj(l['business'])['city']}'
                          .toLowerCase()
                          .contains(search),
                )
                .toList();
            if (items.isEmpty) {
              return Empty(
                'No leads here yet',
                'Add a client, upload Excel, or import a qualified daily lead.',
              );
            }
            return Column(
              children: [
                if (board)
                  SizedBox(
                    height: 520,
                    child: SingleChildScrollView(
                      scrollDirection: Axis.horizontal,
                      child: Row(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: List.generate(8, (index) {
                          final status = index + 1;
                          final group = items
                              .where((l) => l['status'] == status)
                              .toList();
                          return DragTarget<Obj>(
                            onWillAcceptWithDetails: (d) =>
                                d.data['status'] != status,
                            onAcceptWithDetails: (d) async {
                              try {
                                await api.call(
                                  '/api/lead/${d.data['id']}/status',
                                  method: 'PUT',
                                  data: {'status': status},
                                );
                                await refresh();
                                if (context.mounted) {
                                  toast(context, 'Moved to ${stages[status]}');
                                }
                              } catch (e) {
                                if (context.mounted) {
                                  toast(context, e.toString());
                                }
                              }
                            },
                            builder: (context, candidates, rejected) => Container(
                              width: MediaQuery.sizeOf(context).width * .82,
                              margin: const EdgeInsets.only(right: 12),
                              padding: const EdgeInsets.all(10),
                              decoration: BoxDecoration(
                                color: candidates.isNotEmpty
                                    ? Theme.of(
                                        context,
                                      ).colorScheme.primaryContainer
                                    : Theme.of(
                                        context,
                                      ).colorScheme.surfaceContainer,
                                borderRadius: BorderRadius.circular(22),
                              ),
                              child: Column(
                                children: [
                                  Padding(
                                    padding: const EdgeInsets.all(10),
                                    child: Row(
                                      children: [
                                        Expanded(
                                          child: Text(
                                            stages[status],
                                            style: const TextStyle(
                                              fontWeight: FontWeight.w800,
                                            ),
                                          ),
                                        ),
                                        ChipLabel('${group.length}'),
                                      ],
                                    ),
                                  ),
                                  Expanded(
                                    child: group.isEmpty
                                        ? const Center(
                                            child: Text('Drop a lead here'),
                                          )
                                        : ListView(
                                            children: group
                                                .map(
                                                  (
                                                    l,
                                                  ) => LongPressDraggable<Obj>(
                                                    data: l,
                                                    feedback: Material(
                                                      elevation: 8,
                                                      borderRadius:
                                                          BorderRadius.circular(
                                                            18,
                                                          ),
                                                      child: SizedBox(
                                                        width: 270,
                                                        child: LeadTile(l),
                                                      ),
                                                    ),
                                                    childWhenDragging: Opacity(
                                                      opacity: .3,
                                                      child: LeadTile(l),
                                                    ),
                                                    child: LeadTile(l),
                                                  ),
                                                )
                                                .toList(),
                                          ),
                                  ),
                                ],
                              ),
                            ),
                          );
                        }),
                      ),
                    ),
                  ),
                if (!board) ...items.map((l) => LeadTile(l)),
                const SizedBox(height: 10),
                Text('Page $page • ${all.length} saved leads'),
                Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    TextButton(
                      onPressed: page > 1 ? () => setState(() => page--) : null,
                      child: const Text('Previous'),
                    ),
                    TextButton(
                      onPressed: all.length == 100
                          ? () => setState(() => page++)
                          : null,
                      child: const Text('Next'),
                    ),
                  ],
                ),
                if (board)
                  const Text(
                    'Hold a card to drag it. You can also open the card and choose its stage.',
                  ),
              ],
            );
          },
        ),
      ],
    );
  }
}

class ImportExportPage extends StatelessWidget {
  const ImportExportPage({super.key});
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return DetailPage(
      'Client files',
      Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const PageTitle(
            'Bring your clients along',
            'Fill the preset workbook, then upload it into the selected company.',
          ),
          const Note(
            'Up to 500 rows and 5 MB. Provide a business name and phone or email. Duplicate contacts are skipped. Invalid rows must be corrected before import.',
          ),
          ActionButton(
            'Download Excel template',
            () => api.download(
              '/api/clients/template',
              'client-import-template.xlsx',
              'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
            ),
            icon: Icons.download,
          ),
          const SizedBox(height: 12),
          ActionButton(
            'Upload completed workbook',
            () async {
              final picked = await FilePicker.pickFiles(
                type: FileType.custom,
                allowedExtensions: ['xlsx'],
              );
              if (picked.isEmpty) return;
              final file = picked.first;
              if ((await file.length() ?? 0) > 5 * 1024 * 1024) {
                throw ApiFailure('Choose an Excel file smaller than 5 MB.');
              }
              final bytes = await file.readAsBytes();
              if (bytes.length > 5 * 1024 * 1024) {
                throw ApiFailure('Choose a workbook smaller than 5 MB.');
              }
              final form = FormData.fromMap({
                'file': MultipartFile.fromBytes(bytes, filename: file.name),
              });
              final result = obj(
                await api.call(
                  '/api/clients/import',
                  method: 'POST',
                  data: form,
                  cache: false,
                ),
              );
              if (context.mounted) {
                toast(
                  context,
                  text(result['message'], 'Client import completed.'),
                );
              }
            },
            icon: Icons.upload_file,
            tonal: true,
          ),
          const SizedBox(height: 26),
          const PageTitle(
            'Export your CRM',
            'Save a copy through Android’s file dialog.',
          ),
          ...['csv', 'excel', 'json', 'pdf'].map(
            (format) => Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: ActionButton(
                'Save ${format == 'excel' ? 'Excel' : format.toUpperCase()}',
                () => api.download(
                  '/api/lead/export',
                  'aio-clients.${format == 'excel' ? 'xlsx' : format}',
                  format == 'pdf'
                      ? 'application/pdf'
                      : format == 'excel'
                      ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
                      : format == 'csv'
                      ? 'text/csv'
                      : 'application/json',
                  query: {'format': format},
                ),
                icon: Icons.file_download_outlined,
                tonal: true,
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class LeadDetail extends StatelessWidget {
  const LeadDetail(this.id, {super.key});
  final String id;
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return DetailPage(
      'Client details',
      ApiView(
        path: '/api/lead/$id',
        builder: (data, refresh) {
          final l = obj(data),
              b = obj(l['business']),
              audit = obj(b['websiteAnalysis']);
          final status = (l['status'] as num?)?.toInt() ?? 1;
          Future<void> update(String route, Obj payload) async {
            await api.call(
              '/api/lead/$id/$route',
              method: 'PUT',
              data: payload,
            );
          }

          return Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              PageTitle(
                text(b['name']),
                [
                  b['category'],
                  b['city'],
                ].where((v) => text(v).isNotEmpty).join(' • '),
                trailing: IconButton(
                  tooltip: 'Edit client',
                  onPressed: () => clientEditor(context, lead: l),
                  icon: const Icon(Icons.edit_outlined),
                ),
              ),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  ChipLabel(stages[status.clamp(1, 8)]),
                  if (text(b['website']).isEmpty)
                    const ChipLabel('No listed website'),
                ],
              ),
              const SizedBox(height: 18),
              Panel(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    const Text(
                      'CONTACT',
                      style: TextStyle(
                        fontWeight: FontWeight.w800,
                        letterSpacing: 1.4,
                      ),
                    ),
                    const SizedBox(height: 12),
                    SelectableText(text(b['phone'], 'Phone not recorded')),
                    const SizedBox(height: 8),
                    SelectableText(
                      text(
                        b['email'] ?? audit['detectedEmail'],
                        'Email not recorded',
                      ),
                    ),
                    const SizedBox(height: 8),
                    SelectableText(text(b['address'], 'Address not recorded')),
                    const SizedBox(height: 12),
                    Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        if (text(b['phone']).isNotEmpty)
                          OutlinedButton.icon(
                            onPressed: () => api.open('tel:${b['phone']}'),
                            icon: const Icon(Icons.call_outlined),
                            label: const Text('Call'),
                          ),
                        if (text(
                          b['phone'] ?? audit['whatsAppNumber'],
                        ).isNotEmpty)
                          OutlinedButton.icon(
                            onPressed: () => api.open(
                              'https://wa.me/${text(audit['whatsAppNumber'] ?? b['phone']).replaceAll(RegExp(r'\D'), '')}',
                            ),
                            icon: const Icon(Icons.chat_outlined),
                            label: const Text('WhatsApp'),
                          ),
                        if (text(
                          b['email'] ?? audit['detectedEmail'],
                        ).isNotEmpty)
                          OutlinedButton.icon(
                            onPressed: () => api.open(
                              Uri(
                                scheme: 'mailto',
                                path: text(
                                  b['email'] ?? audit['detectedEmail'],
                                ),
                              ).toString(),
                            ),
                            icon: const Icon(Icons.email_outlined),
                            label: const Text('Email'),
                          ),
                        if (text(b['website']).isNotEmpty)
                          OutlinedButton.icon(
                            onPressed: () => api.open(text(b['website'])),
                            icon: const Icon(Icons.language),
                            label: const Text('Website'),
                          ),
                        if (text(b['googleMapsUrl']).isNotEmpty)
                          OutlinedButton.icon(
                            onPressed: () => api.open(text(b['googleMapsUrl'])),
                            icon: const Icon(Icons.map_outlined),
                            label: const Text('Maps'),
                          ),
                      ],
                    ),
                  ],
                ),
              ),
              Panel(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Text(
                      'Next step',
                      style: Theme.of(context).textTheme.titleMedium,
                    ),
                    const SizedBox(height: 12),
                    DropdownButtonFormField<int>(
                      key: ValueKey('$id:$status:${api.revision}'),
                      initialValue: status,
                      isExpanded: true,
                      decoration: const InputDecoration(
                        labelText: 'Pipeline stage',
                      ),
                      items: List.generate(
                        8,
                        (i) => DropdownMenuItem(
                          value: i + 1,
                          child: Text(stages[i + 1]),
                        ),
                      ),
                      onChanged: (v) async {
                        if (v == null || v == status) return;
                        try {
                          await update('status', {'status': v});
                        } catch (e) {
                          api.change();
                          if (context.mounted) toast(context, e.toString());
                        }
                      },
                    ),
                    const SizedBox(height: 10),
                    ListTile(
                      contentPadding: EdgeInsets.zero,
                      title: const Text('Follow-up reminder'),
                      subtitle: Text(date(l['reminderDate'])),
                      trailing: const Icon(Icons.edit_calendar_outlined),
                      onTap: () => editForm(
                        context,
                        'Schedule follow-up',
                        [
                          F(
                            'reminderDate',
                            'Date and time',
                            value: text(l['reminderDate']),
                            dateTime: true,
                          ),
                        ],
                        save: (v) => update('reminder', {
                          'reminderDate': text(v['reminderDate']).isEmpty
                              ? null
                              : v['reminderDate'],
                        }),
                      ),
                    ),
                    ListTile(
                      contentPadding: EdgeInsets.zero,
                      title: const Text('Tags'),
                      subtitle: Text(text(l['tags'], 'Add tags')),
                      trailing: const Icon(Icons.sell_outlined),
                      onTap: () => editForm(context, 'Edit tags', [
                        F('tags', 'Tags', value: text(l['tags'])),
                      ], save: (v) => update('tags', v)),
                    ),
                    if (api.admin)
                      ApiView(
                        path: '/api/admin/users',
                        cache: false,
                        builder: (users, _) => DropdownButtonFormField<String>(
                          key: ValueKey('assignment:$id:${api.revision}'),
                          initialValue:
                              rows(
                                users,
                              ).any((u) => u['id'] == l['assignedUserId'])
                              ? text(l['assignedUserId'])
                              : '',
                          isExpanded: true,
                          decoration: const InputDecoration(
                            labelText: 'Assigned to',
                          ),
                          items: [
                            const DropdownMenuItem(
                              value: '',
                              child: Text('Unassigned'),
                            ),
                            ...rows(users).map(
                              (u) => DropdownMenuItem(
                                value: text(u['id']),
                                child: Text(
                                  '${u['firstName']} ${u['lastName']}',
                                  overflow: TextOverflow.ellipsis,
                                ),
                              ),
                            ),
                          ],
                          onChanged: (v) async {
                            try {
                              await update('assign', {
                                'assignedUserId': v == '' ? null : v,
                              });
                            } catch (e) {
                              api.change();
                              if (context.mounted) toast(context, e.toString());
                            }
                          },
                        ),
                      ),
                  ],
                ),
              ),
              Panel(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Row(
                      children: [
                        Expanded(
                          child: Text(
                            'Conversation notes',
                            style: Theme.of(context).textTheme.titleMedium,
                          ),
                        ),
                        IconButton(
                          tooltip: 'Edit notes',
                          onPressed: () => editForm(context, 'Edit notes', [
                            F(
                              'notes',
                              'Notes',
                              value: text(l['notes']),
                              lines: 7,
                            ),
                          ], save: (v) => update('notes', v)),
                          icon: const Icon(Icons.edit_outlined),
                        ),
                      ],
                    ),
                    SelectableText(
                      text(
                        l['notes'],
                        'No notes yet. Record the outcome of your next conversation.',
                      ),
                    ),
                    const SizedBox(height: 10),
                    ActionButton(
                      'Clean notes and suggest next step',
                      () async {
                        final result = await api.call(
                          '/api/assistant/summarize-notes',
                          method: 'POST',
                          data: {'leadId': id, 'notes': l['notes']},
                        );
                        if (context.mounted) {
                          await launch(
                            context,
                            DetailPage('Notes advice', InfoBlocks(result)),
                          );
                        }
                      },
                      enabled: text(l['notes']).trim().length >= 3,
                      tonal: true,
                      icon: Icons.auto_awesome,
                    ),
                  ],
                ),
              ),
              ActionButton('Prepare outreach and proposal', () async {
                await launch(context, SalesDraftPage(id, text(b['name'])));
              }, icon: Icons.edit_note),
              const SizedBox(height: 12),
              ActionButton(
                'Record a reviewed change or interaction',
                () async {
                  await launch(context, RecordChangePage(id));
                },
                tonal: true,
                icon: Icons.fact_check_outlined,
              ),
              const SizedBox(height: 14),
              Panel(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Text(
                      'Website evidence',
                      style: Theme.of(context).textTheme.titleMedium,
                    ),
                    const SizedBox(height: 10),
                    if (audit.isEmpty)
                      const Text(
                        'No saved website audit. Missing data is not a confirmed website defect.',
                      )
                    else ...[
                      Text('Last inspected: ${date(audit['analyzedAt'])}'),
                      const SizedBox(height: 10),
                      ...[
                        'hasHttps',
                        'mobileFriendly',
                        'seoTitle',
                        'seoDescription',
                        'detectedTechStack',
                        'pageSpeedScore',
                      ].map(
                        (key) => Padding(
                          padding: const EdgeInsets.only(bottom: 8),
                          child: Text(
                            '${label(key)}: ${audit[key] is bool ? (audit[key] == true ? 'Detected' : 'Not detected') : text(audit[key], 'Not measured')}',
                          ),
                        ),
                      ),
                    ],
                    ActionButton(
                      'Queue a fresh audit',
                      () async {
                        await api.call('/api/lead/$id/analyze', method: 'POST');
                        if (context.mounted) {
                          toast(
                            context,
                            'Audit queued. Refresh this record after it completes.',
                          );
                        }
                      },
                      icon: Icons.refresh,
                      tonal: true,
                    ),
                  ],
                ),
              ),
              const PageTitle(
                'Activity',
                'The recorded history of this client.',
              ),
              ...rows(l['timelines']).map(
                (t) => Panel(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        label(text(t['actionType'])),
                        style: const TextStyle(fontWeight: FontWeight.bold),
                      ),
                      const SizedBox(height: 6),
                      SelectableText(timelineDetails(text(t['details']))),
                      const SizedBox(height: 8),
                      Text(
                        date(t['createdAt']),
                        style: Theme.of(context).textTheme.labelSmall,
                      ),
                    ],
                  ),
                ),
              ),
              ApiView(
                path: '/api/workbench/interactions/$id',
                builder: (v, _) => ExpansionTile(
                  title: const Text('Reviewed interactions'),
                  children: rows(v)
                      .map(
                        (i) => ListTile(
                          title: Text('${i['channel']} • ${i['direction']}'),
                          subtitle: Text(
                            '${i['body']}\n${date(i['occurredAt'])}',
                          ),
                        ),
                      )
                      .toList(),
                ),
              ),
            ],
          );
        },
      ),
    );
  }
}

String timelineDetails(String value) {
  try {
    final d = obj(jsonDecode(value));
    if (d.isNotEmpty) {
      return [
        if (d['Service'] != null) text(d['Service']),
        if (d['Evidence'] is List) ...List.from(d['Evidence']).map(text),
        if (d['Evidence'] is String) text(d['Evidence']),
        if (d['Outcome'] != null) text(d['Outcome']),
      ].join('\n');
    }
  } catch (_) {}
  return value;
}
