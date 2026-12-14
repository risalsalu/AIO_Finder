import 'dart:convert';
import 'package:flutter/material.dart';
import 'core.dart';
import 'ui.dart';
import 'crm.dart';

class LeadPicker extends StatelessWidget {
  const LeadPicker({
    super.key,
    required this.value,
    required this.changed,
    this.optional = true,
  });
  final String value;
  final ValueChanged<String> changed;
  final bool optional;
  @override
  Widget build(BuildContext context) => ApiView(
    path: '/api/lead',
    query: {'pageSize': 1000},
    builder: (d, _) => DropdownButtonFormField<String>(
      initialValue: rows(d).any((l) => l['id'] == value) ? value : '',
      isExpanded: true,
      decoration: const InputDecoration(labelText: 'Client / lead'),
      items: [
        DropdownMenuItem(
          value: '',
          child: Text(optional ? 'No lead selected' : 'Choose a client'),
        ),
        ...rows(d).map(
          (l) => DropdownMenuItem(
            value: text(l['id']),
            child: Text(
              text(obj(l['business'])['name']),
              overflow: TextOverflow.ellipsis,
            ),
          ),
        ),
      ],
      onChanged: (v) => changed(v ?? ''),
    ),
  );
}

class ReviewPage extends StatefulWidget {
  const ReviewPage({super.key, this.embedded = false});
  final bool embedded;
  @override
  State<ReviewPage> createState() => _ReviewState();
}

class _ReviewState extends State<ReviewPage> {
  Widget shell(String title, Widget content) =>
      widget.embedded ? content : DetailPage(title, content);
  String status = 'Pending';
  int page = 1;
  @override
  Widget build(BuildContext context) => shell(
    'Review',
    Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const PageTitle(
          'Review before action',
          'Approve the wording or apply an explicitly reviewed CRM change. Messages are never sent from this queue.',
        ),
        SingleChildScrollView(
          scrollDirection: Axis.horizontal,
          child: Row(
            children: ['Pending', 'Approved', 'Rejected', 'Applied', 'All']
                .map(
                  (v) => Padding(
                    padding: const EdgeInsets.only(right: 8),
                    child: ChoiceChip(
                      label: Text(v),
                      selected: status == v,
                      onSelected: (_) => setState(() {
                        status = v;
                        page = 1;
                      }),
                    ),
                  ),
                )
                .toList(),
          ),
        ),
        const SizedBox(height: 14),
        ApiView(
          path: '/api/reviews',
          query: {'status': status, 'page': page},
          builder: (d, _) => Column(
            children: [
              if (rows(obj(d)['items']).isEmpty)
                const Empty(
                  'Nothing waiting here',
                  'Draft messages or structured changes, then save them for review.',
                ),
              ...rows(obj(d)['items']).map(
                (r) => Panel(
                  child: ListTile(
                    contentPadding: EdgeInsets.zero,
                    title: Text(
                      text(r['title']),
                      style: const TextStyle(fontWeight: FontWeight.bold),
                    ),
                    subtitle: Text(
                      '${label(text(r['kind']))} • ${r['status']} • Version ${r['version']}',
                    ),
                    trailing: const Icon(Icons.chevron_right),
                    onTap: () => launch(context, ReviewDetail(text(r['id']))),
                  ),
                ),
              ),
              Row(
                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                children: [
                  TextButton(
                    onPressed: page > 1 ? () => setState(() => page--) : null,
                    child: const Text('Previous'),
                  ),
                  Text('Page $page'),
                  TextButton(
                    onPressed: page * 25 < (obj(d)['total'] as num? ?? 0)
                        ? () => setState(() => page++)
                        : null,
                    child: const Text('Next'),
                  ),
                ],
              ),
            ],
          ),
        ),
      ],
    ),
  );
}

class ReviewDetail extends StatelessWidget {
  const ReviewDetail(this.id, {super.key});
  final String id;
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return DetailPage(
      'Review draft',
      ApiView(
        path: '/api/reviews/$id',
        builder: (d, _) {
          final response = obj(d), draft = obj(response['draft']);
          final stale =
              response['stale'] == true || response['knowledgeStale'] == true;
          dynamic parse(dynamic value) {
            try {
              return jsonDecode(text(value));
            } catch (_) {
              return null;
            }
          }

          Future<void> decide(String action) async {
            if (!await confirm(
              context,
              '${label(action)} this draft?',
              action == 'apply'
                  ? 'This will apply the structured fields shown below to the selected CRM record.'
                  : 'The review status will change. No message will be sent.',
            )) {
              return;
            }
            await api.call(
              '/api/reviews/$id/$action',
              method: 'POST',
              data: {'version': draft['version']},
            );
          }

          return Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              PageTitle(
                text(draft['title']),
                '${label(text(draft['kind']))} • ${draft['status']} • Version ${draft['version']}',
              ),
              if (stale)
                const Note(
                  'The lead or approved knowledge changed. Refresh, review the current facts, and explicitly edit/rebase or regenerate this draft before approving or applying.',
                  error: true,
                ),
              Panel(child: SelectableText(text(draft['body']))),
              CopyText(text(draft['body'])),
              if (draft['payloadJson'] != null)
                Panel(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      const Text(
                        'Proposed structured change',
                        style: TextStyle(fontWeight: FontWeight.bold),
                      ),
                      const SizedBox(height: 12),
                      InfoBlocks(parse(draft['payloadJson'])),
                    ],
                  ),
                ),
              if (response['currentLead'] != null)
                ExpansionTile(
                  title: const Text('Current CRM facts'),
                  children: [InfoBlocks(response['currentLead'])],
                ),
              if (draft['status'] != 'Applied') ...[
                ActionButton(
                  'Edit draft and rebase facts',
                  () async {
                    await editForm(
                      context,
                      'Edit review draft',
                      [
                        F(
                          'title',
                          'Title',
                          value: text(draft['title']),
                          required: true,
                        ),
                        F(
                          'body',
                          'Draft wording',
                          value: text(draft['body']),
                          required: true,
                          lines: 9,
                        ),
                      ],
                      save: (v) => api
                          .call(
                            '/api/reviews/$id',
                            method: 'PUT',
                            data: {...v, 'version': draft['version']},
                          )
                          .then((_) {}),
                    );
                  },
                  icon: Icons.edit_outlined,
                  tonal: true,
                ),
                const SizedBox(height: 12),
                if (draft['status'] == 'Pending')
                  ActionButton(
                    'Approve draft',
                    () => decide('approve'),
                    enabled: !stale,
                    icon: Icons.verified_outlined,
                  ),
                const SizedBox(height: 8),
                ActionButton(
                  'Reject draft',
                  () => decide('reject'),
                  tonal: true,
                  icon: Icons.close,
                ),
                if (draft['status'] == 'Approved' &&
                    [
                      'crm-change',
                      'interaction',
                      'deal-facts',
                    ].contains(draft['kind'])) ...[
                  const SizedBox(height: 10),
                  ActionButton(
                    'Apply reviewed change to CRM',
                    () => decide('apply'),
                    enabled: !stale,
                    icon: Icons.task_alt,
                  ),
                ],
              ],
              if (draft['leadId'] != null)
                TextButton.icon(
                  onPressed: () =>
                      launch(context, LeadDetail(text(draft['leadId']))),
                  icon: const Icon(Icons.person_outline),
                  label: const Text('Open client'),
                ),
              ExpansionTile(
                title: const Text('Source evidence'),
                children: [InfoBlocks(parse(draft['sourcesJson']))],
              ),
              ExpansionTile(
                title: const Text('Revision history'),
                children: rows(response['revisions'])
                    .map(
                      (r) => ListTile(
                        title: Text('Version ${r['version']} • ${r['status']}'),
                        subtitle: Text(
                          '${r['action']}\n${r['body']}\n${date(r['createdAt'])}',
                        ),
                      ),
                    )
                    .toList(),
              ),
            ],
          );
        },
      ),
    );
  }
}

class KnowledgePage extends StatelessWidget {
  const KnowledgePage({super.key});
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    Future<void> edit([Obj? entry]) async {
      await editForm(
        context,
        entry == null ? 'Add company knowledge' : 'Edit company knowledge',
        [
          F('title', 'Title', value: text(entry?['title']), required: true),
          F(
            'category',
            'Category',
            value: text(entry?['category'], 'services'),
            options: [
              'services',
              'pricing',
              'portfolio',
              'terms',
              'faq',
              'playbook',
            ],
          ),
          F(
            'content',
            'Actual company information',
            value: text(entry?['content']),
            required: true,
            min: 10,
            lines: 9,
          ),
          F(
            'sourceUrl',
            'Reference URL (optional)',
            value: text(entry?['sourceUrl']),
          ),
        ],
        heading: const Note(
          'Editing an entry returns it to Draft. Only approved company knowledge is used as approved evidence.',
        ),
        save: (v) async {
          await api.call(
            entry == null ? '/api/knowledge' : '/api/knowledge/${entry['id']}',
            method: entry == null ? 'POST' : 'PUT',
            data: {
              ...v,
              'sourceUrl': text(v['sourceUrl']).isEmpty ? null : v['sourceUrl'],
              if (entry != null) 'version': entry['version'],
            },
          );
        },
      );
    }

    return DetailPage(
      'Company knowledge',
      Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const PageTitle(
            'Your team’s source of truth',
            'Keep approved services, portfolio, prices, and terms in the correct company workspace.',
          ),
          ActionButton('Add knowledge entry', () => edit(), icon: Icons.add),
          const SizedBox(height: 16),
          ApiView(
            path: '/api/knowledge',
            builder: (d, _) {
              final list = rows(obj(d)['items']);
              return Column(
                children: [
                  if (list.isEmpty)
                    const Empty(
                      'No company knowledge yet',
                      'Add actual company information. Prices and portfolio claims are never prefilled.',
                    ),
                  ...list.map(
                    (k) => Panel(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          Text(
                            text(k['title']),
                            style: Theme.of(context).textTheme.titleMedium
                                ?.copyWith(fontWeight: FontWeight.bold),
                          ),
                          const SizedBox(height: 8),
                          Wrap(
                            spacing: 8,
                            children: [
                              ChipLabel(text(k['category'])),
                              ChipLabel('${k['status']} • v${k['version']}'),
                            ],
                          ),
                          const SizedBox(height: 14),
                          SelectableText(text(k['content'])),
                          if (text(k['sourceUrl']).isNotEmpty)
                            TextButton.icon(
                              onPressed: () => api.open(text(k['sourceUrl'])),
                              icon: const Icon(Icons.link),
                              label: const Text('Open reference'),
                            ),
                          const SizedBox(height: 10),
                          OutlinedButton.icon(
                            onPressed: () => edit(k),
                            icon: const Icon(Icons.edit_outlined),
                            label: const Text('Edit entry'),
                          ),
                          if (api.admin)
                            ActionButton(
                              k['status'] == 'Approved'
                                  ? 'Withdraw approval'
                                  : 'Approve entry',
                              () async {
                                if (!await confirm(
                                  context,
                                  'Change knowledge approval?',
                                  'This affects which version is available as approved source material.',
                                )) {
                                  return;
                                }
                                await api.call(
                                  '/api/knowledge/${k['id']}/${k['status'] == 'Approved' ? 'withdraw' : 'approve'}',
                                  method: 'POST',
                                  data: {'version': k['version']},
                                );
                              },
                              icon: Icons.verified_outlined,
                            ),
                          ExpansionTile(
                            title: const Text('Version history'),
                            children: [
                              ApiView(
                                path: '/api/knowledge/${k['id']}/history',
                                builder: (v, _) => Column(
                                  children: rows(v)
                                      .map(
                                        (h) => ListTile(
                                          title: Text(
                                            'Version ${h['version']} • ${h['status']}',
                                          ),
                                          subtitle: Text(text(h['content'])),
                                        ),
                                      )
                                      .toList(),
                                ),
                              ),
                            ],
                          ),
                        ],
                      ),
                    ),
                  ),
                ],
              );
            },
          ),
        ],
      ),
    );
  }
}

class WorkbenchPage extends StatefulWidget {
  const WorkbenchPage({super.key});
  @override
  State<WorkbenchPage> createState() => _WorkbenchState();
}

class _WorkbenchState extends State<WorkbenchPage> {
  String task = 'research', lead = '', language = 'English';
  bool consent = false;
  final input = TextEditingController(), body = TextEditingController();
  Obj? result;
  final tasks = [
    'research',
    'knowledge',
    'reply',
    'meeting',
    'transcript',
    'proposal-review',
    'sequence',
    'translation',
    'coaching',
    'onboarding',
    'renewal',
    'pipeline',
    'report',
    'data-quality',
  ];
  @override
  void dispose() {
    input.dispose();
    body.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return DetailPage(
      'AI Workbench',
      Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const PageTitle(
            'Prepare with context',
            'Research, plan, translate, or review. Generation creates drafts; you decide what to save.',
          ),
          DropdownButtonFormField<String>(
            initialValue: task,
            isExpanded: true,
            decoration: const InputDecoration(labelText: 'Task'),
            items: tasks
                .map((t) => DropdownMenuItem(value: t, child: Text(label(t))))
                .toList(),
            onChanged: (v) => setState(() => task = v ?? task),
          ),
          const SizedBox(height: 14),
          LeadPicker(value: lead, changed: (v) => setState(() => lead = v)),
          const SizedBox(height: 14),
          DropdownButtonFormField<String>(
            initialValue: language,
            decoration: const InputDecoration(labelText: 'Language'),
            items: [
              'English',
              'Malayalam',
              'Hindi',
              'Tamil',
              'Arabic',
            ].map((l) => DropdownMenuItem(value: l, child: Text(l))).toList(),
            onChanged: (v) => setState(() => language = v ?? language),
          ),
          const SizedBox(height: 14),
          TextField(
            controller: input,
            minLines: 5,
            maxLines: 12,
            maxLength: 5000,
            decoration: const InputDecoration(
              labelText: 'Text, context, transcript or question',
              alignLabelWithHint: true,
            ),
          ),
          Consent(consent, (v) => setState(() => consent = v)),
          ActionButton('Generate draft', () async {
            final response = obj(
              await api.call(
                '/api/workbench/generate',
                method: 'POST',
                data: {
                  'task': task,
                  'leadId': lead.isEmpty ? null : lead,
                  'input': input.text,
                  'language': language,
                  'allowExternalProcessing': consent,
                },
              ),
            );
            if (mounted) {
              setState(() {
                result = response;
                body.text = text(response['body']);
              });
            }
          }, icon: Icons.auto_awesome),
          if (result != null) ...[
            const SizedBox(height: 20),
            if (text(result!['warning']).isNotEmpty)
              Note(text(result!['warning'])),
            Text(
              text(result!['mode']),
              style: Theme.of(context).textTheme.labelMedium,
            ),
            const SizedBox(height: 8),
            TextField(
              controller: body,
              minLines: 8,
              maxLines: 24,
              decoration: const InputDecoration(
                labelText: 'Review and edit the draft',
                alignLabelWithHint: true,
              ),
            ),
            CopyText(body.text),
            ActionButton('Save draft for review', () async {
              await api.call(
                '/api/reviews',
                method: 'POST',
                data: {
                  'kind': result!['kind'],
                  'title': result!['title'],
                  'body': body.text.trim(),
                  'leadId': result!['leadId'],
                  'knowledgeIds': result!['knowledgeIds'],
                  'knowledgeVersions': result!['knowledgeVersions'],
                  'providedContext': result!['providedContext'],
                },
              );
              if (context.mounted) toast(context, 'Draft saved for review.');
            }, icon: Icons.fact_check_outlined),
            ExpansionTile(
              title: const Text('Saved evidence'),
              children: [InfoBlocks(result!['sources'])],
            ),
          ],
          const SizedBox(height: 24),
          OutlinedButton.icon(
            onPressed: lead.isEmpty
                ? null
                : () => launch(context, RecordChangePage(lead)),
            icon: const Icon(Icons.note_add_outlined),
            label: const Text('Propose a CRM change or record interaction'),
          ),
        ],
      ),
    );
  }
}

class RecordChangePage extends StatefulWidget {
  const RecordChangePage(this.id, {super.key});
  final String id;
  @override
  State<RecordChangePage> createState() => _RecordState();
}

class _RecordState extends State<RecordChangePage> {
  String kind = 'crm-change';
  Obj? done;
  Future<void> edit() async {
    final api = AppScope.of(context);
    final fields = <F>[
      F(
        'body',
        kind == 'qualification'
            ? 'Observed evidence'
            : 'Review notes / conversation',
        required: true,
        min: 5,
        lines: 5,
      ),
    ];
    if (kind == 'crm-change') {
      fields.addAll([
        F(
          'status',
          'Proposed stage',
          value: 'Keep current',
          options: ['Keep current', ...stages.sublist(1)],
        ),
        F(
          'replaceNotes',
          'Replace CRM notes with this text?',
          value: 'No',
          options: ['No', 'Yes'],
        ),
        F(
          'reminderAction',
          'Reminder',
          value: 'Keep current',
          options: ['Keep current', 'Set a date', 'Clear reminder'],
        ),
        F('reminderDate', 'Reminder date and time', dateTime: true),
      ]);
    }
    if (kind == 'interaction') {
      fields.addAll([
        F(
          'channel',
          'Channel',
          value: 'call',
          options: ['email', 'whatsapp', 'call', 'meeting', 'note'],
        ),
        F(
          'direction',
          'Direction',
          value: 'inbound',
          options: ['inbound', 'outbound', 'internal'],
        ),
        F(
          'occurredAt',
          'When the interaction happened',
          value: DateTime.now().toUtc().toIso8601String(),
          dateTime: true,
          required: true,
        ),
      ]);
    }
    if (kind == 'deal-facts') {
      fields.addAll([
        F('agreedValue', 'Actual agreed amount (optional)', numeric: true),
        F(
          'currency',
          'Currency',
          value: 'INR',
          options: ['INR', 'USD', 'AED', 'EUR', 'GBP'],
        ),
        F(
          'expectedCloseDate',
          'Expected close date (optional)',
          dateOnly: true,
        ),
        F('renewalDate', 'Recorded renewal date (optional)', dateOnly: true),
      ]);
    }
    if (kind == 'qualification') {
      fields.addAll([
        F('service', 'Service', value: 'Website', options: services.sublist(1)),
        F(
          'outcome',
          'Observed outcome',
          value: 'Contacted',
          options: [
            'NeedConfirmed',
            'NoNeed',
            'Contacted',
            'NoResponse',
            'Qualified',
            'DemoBooked',
            'ProposalSent',
            'Won',
            'Lost',
          ],
        ),
        F('sourceUrl', 'Reference URL (optional)'),
      ]);
    }
    await editForm(
      context,
      label(kind),
      fields,
      submit: kind == 'qualification' ? 'Save observation' : 'Save for review',
      save: (v) async {
        if (kind == 'qualification') {
          await api.call(
            '/api/prospects/${widget.id}/observations',
            method: 'POST',
            data: {
              'service': v['service'],
              'outcome': v['outcome'],
              'evidence': v['body'],
              'sourceUrl': text(v['sourceUrl']).isEmpty ? null : v['sourceUrl'],
            },
          );
        } else {
          final payload = <String, dynamic>{
            'leadId': widget.id,
            'kind': kind,
            'title': '${label(kind)} for client',
            'body': v['body'],
          };
          if (kind == 'crm-change') {
            final reminder = text(v['reminderAction']);
            if (reminder == 'Set a date' && text(v['reminderDate']).isEmpty) {
              throw ApiFailure('Choose the follow-up date.');
            }
            payload['crm'] = {
              'status': v['status'] == 'Keep current'
                  ? null
                  : stages.indexOf(v['status']),
              'replaceNotes': v['replaceNotes'] == 'Yes',
              'notes': v['replaceNotes'] == 'Yes' ? v['body'] : null,
              'changeReminder': reminder != 'Keep current',
              'reminderDate': reminder == 'Set a date'
                  ? v['reminderDate']
                  : null,
            };
          }
          if (kind == 'interaction') {
            payload['interaction'] = {
              'channel': v['channel'],
              'direction': v['direction'],
              'occurredAt': v['occurredAt'],
            };
          }
          if (kind == 'deal-facts') {
            payload['deal'] = {
              'agreedValue': text(v['agreedValue']).isEmpty
                  ? null
                  : num.tryParse(v['agreedValue']),
              'currency': v['currency'],
              'expectedCloseDate': text(v['expectedCloseDate']).isEmpty
                  ? null
                  : v['expectedCloseDate'],
              'renewalDate': text(v['renewalDate']).isEmpty
                  ? null
                  : v['renewalDate'],
            };
          }
          await api.call('/api/reviews', method: 'POST', data: payload);
        }
        if (mounted) {
          setState(
            () => done = {
              'message': kind == 'qualification'
                  ? 'Observation saved.'
                  : 'Saved for human review. Approve and apply it from the review queue.',
            },
          );
        }
      },
    );
  }

  @override
  Widget build(BuildContext context) => DetailPage(
    'Record the next step',
    Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const PageTitle(
          'Make the record useful',
          'Capture facts from a real conversation. Structured changes need review before they are applied.',
        ),
        DropdownButtonFormField<String>(
          initialValue: kind,
          decoration: const InputDecoration(labelText: 'Record type'),
          items: ['crm-change', 'interaction', 'deal-facts', 'qualification']
              .map((k) => DropdownMenuItem(value: k, child: Text(label(k))))
              .toList(),
          onChanged: (v) => setState(() {
            kind = v ?? kind;
            done = null;
          }),
        ),
        const SizedBox(height: 20),
        ActionButton('Enter ${label(kind)}', edit, icon: Icons.edit_note),
        if (done != null) ...[
          const SizedBox(height: 16),
          Note(text(done!['message'])),
        ],
        const SizedBox(height: 16),
        OutlinedButton(
          onPressed: () => launch(context, const ReviewPage()),
          child: const Text('Open review queue'),
        ),
      ],
    ),
  );
}

class QualificationPage extends StatefulWidget {
  const QualificationPage({super.key});
  @override
  State<QualificationPage> createState() => _QualificationState();
}

class _QualificationState extends State<QualificationPage> {
  String service = 'Any', confidence = 'Any', search = '';
  int minimum = 30, page = 1;
  bool best = false;
  @override
  Widget build(BuildContext context) => DetailPage(
    'Lead qualification',
    Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const PageTitle(
          'Match the service to the evidence',
          'Compare service-fit signals and record actual sales outcomes. Scores are not purchase probabilities.',
        ),
        TextField(
          decoration: const InputDecoration(
            labelText: 'Business, category or city',
            prefixIcon: Icon(Icons.search),
          ),
          onSubmitted: (v) => setState(() {
            search = v;
            page = 1;
          }),
        ),
        const SizedBox(height: 12),
        DropdownButtonFormField<String>(
          initialValue: service,
          isExpanded: true,
          decoration: const InputDecoration(labelText: 'Service'),
          items: services
              .map((s) => DropdownMenuItem(value: s, child: Text(label(s))))
              .toList(),
          onChanged: (v) => setState(() {
            service = v ?? 'Any';
            page = 1;
          }),
        ),
        const SizedBox(height: 12),
        DropdownButtonFormField<String>(
          initialValue: confidence,
          decoration: const InputDecoration(labelText: 'Confidence'),
          items: [
            'Any',
            'Low',
            'Medium',
            'High',
          ].map((s) => DropdownMenuItem(value: s, child: Text(s))).toList(),
          onChanged: (v) => setState(() {
            confidence = v ?? 'Any';
            page = 1;
          }),
        ),
        const SizedBox(height: 12),
        DropdownButtonFormField<int>(
          initialValue: minimum,
          decoration: const InputDecoration(
            labelText: 'Minimum service-fit score',
          ),
          items: [
            0,
            30,
            60,
            80,
          ].map((s) => DropdownMenuItem(value: s, child: Text('$s+'))).toList(),
          onChanged: (v) => setState(() {
            minimum = v ?? 0;
            page = 1;
          }),
        ),
        SwitchListTile(
          contentPadding: EdgeInsets.zero,
          title: const Text('Best open prospects only'),
          value: best,
          onChanged: (v) => setState(() {
            best = v;
            page = 1;
          }),
        ),
        ApiView(
          path: '/api/prospects',
          query: {
            'page': page,
            'pageSize': 25,
            'minScore': minimum,
            'bestOnly': best,
            if (service != 'Any') 'service': service,
            if (confidence != 'Any') 'confidence': confidence,
            'search': search,
          },
          builder: (d, _) {
            final data = obj(d), list = rows(data['items']);
            return Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                if (list.isEmpty)
                  const Empty(
                    'No matching qualifications',
                    'Adjust your filters or record a conversation outcome for a saved lead.',
                  ),
                ...list.map(
                  (l) => Panel(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        Text(
                          text(obj(l['business'])['name']),
                          style: Theme.of(context).textTheme.titleMedium
                              ?.copyWith(fontWeight: FontWeight.bold),
                        ),
                        ...rows(l['opportunities'])
                            .where(
                              (o) =>
                                  service == 'Any' || o['service'] == service,
                            )
                            .map(
                              (o) => ExpansionTile(
                                tilePadding: EdgeInsets.zero,
                                title: Text(label(text(o['service']))),
                                subtitle: Text(opportunityScoreText(o)),
                                children: [
                                  ...List.from(o['evidence'] ?? []).map(
                                    (e) => Padding(
                                      padding: const EdgeInsets.only(bottom: 8),
                                      child: Text('• $e'),
                                    ),
                                  ),
                                  Note(text(o['nextQuestion'])),
                                ],
                              ),
                            ),
                        Wrap(
                          spacing: 10,
                          children: [
                            TextButton(
                              onPressed: () =>
                                  launch(context, LeadDetail(text(l['id']))),
                              child: const Text('Open CRM'),
                            ),
                            TextButton(
                              onPressed: () => launch(
                                context,
                                RecordChangePage(text(l['id'])),
                              ),
                              child: const Text('Record observation'),
                            ),
                          ],
                        ),
                        if (rows(l['history']).isNotEmpty)
                          ExpansionTile(
                            title: const Text('Recorded outcomes'),
                            children: rows(l['history'])
                                .map(
                                  (h) => Panel(
                                    child: InfoBlocks(h['observation']),
                                  ),
                                )
                                .toList(),
                          ),
                      ],
                    ),
                  ),
                ),
                Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    TextButton(
                      onPressed: page > 1 ? () => setState(() => page--) : null,
                      child: const Text('Previous'),
                    ),
                    Text('Page $page'),
                    TextButton(
                      onPressed: page * 25 < (data['total'] as num? ?? 0)
                          ? () => setState(() => page++)
                          : null,
                      child: const Text('Next'),
                    ),
                  ],
                ),
                Note(text(data['modelStatus'])),
              ],
            );
          },
        ),
      ],
    ),
  );
}
