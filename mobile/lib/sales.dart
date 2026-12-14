import 'package:flutter/material.dart';
import 'core.dart';
import 'ui.dart';
import 'crm.dart';
import 'discovery.dart';
import 'files.dart';

class HomeScreen extends StatelessWidget {
  const HomeScreen({super.key});
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Container(
          padding: const EdgeInsets.all(24),
          margin: const EdgeInsets.only(bottom: 20),
          decoration: BoxDecoration(
            gradient: const LinearGradient(
              colors: [Color(0xff173f38), Color(0xff126b5b)],
              begin: Alignment.topLeft,
              end: Alignment.bottomRight,
            ),
            borderRadius: BorderRadius.circular(26),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'HELLO, ${text(api.session?['firstName'], 'TEAM').toUpperCase()}',
                style: const TextStyle(
                  color: Color(0xffd4b470),
                  letterSpacing: 1.7,
                  fontWeight: FontWeight.w700,
                ),
              ),
              const SizedBox(height: 12),
              const Text(
                'Make the next\nconversation count.',
                style: TextStyle(
                  fontSize: 30,
                  fontWeight: FontWeight.w800,
                  color: Colors.white,
                  height: 1.15,
                  letterSpacing: -1,
                ),
              ),
              const SizedBox(height: 14),
              const Text(
                'Real leads. Clear priorities. One workspace.',
                style: TextStyle(color: Colors.white70),
              ),
              const SizedBox(height: 18),
              FilledButton.tonalIcon(
                onPressed: () => launch(
                  context,
                  DetailPage('Find leads', const DiscoveryScreen()),
                ),
                icon: const Icon(Icons.travel_explore),
                label: const Text('Find businesses'),
              ),
            ],
          ),
        ),
        ApiView(
          path: '/api/lead/summary',
          builder: (d, _) {
            final s = obj(d);
            return Stats({
              'CRM leads': s['totalLeads'],
              'New leads': s['newLeads'],
              'Meetings': s['meetings'],
              'Clients': s['clients'],
            });
          },
        ),
        const SizedBox(height: 8),
        const PageTitle(
          'Today’s priorities',
          'Due follow-ups and saved opportunities, with a reason for every suggestion.',
        ),
        ApiView(
          path: '/api/sales/shortlist',
          builder: (d, _) {
            final list = rows(obj(d)['items']);
            return Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                if (list.isEmpty)
                  const Empty(
                    'A fresh start',
                    'Import daily leads or add a client to begin working your pipeline.',
                  ),
                ...list.map(
                  (l) => Panel(
                    child: InkWell(
                      onTap: () => launch(
                        context,
                        SalesDraftPage(text(l['id']), text(l['name'])),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Row(
                            children: [
                              Expanded(
                                child: Text(
                                  text(l['name']),
                                  style: Theme.of(context).textTheme.titleMedium
                                      ?.copyWith(fontWeight: FontWeight.bold),
                                ),
                              ),
                              ChipLabel('${l['priority']} pts'),
                            ],
                          ),
                          const SizedBox(height: 8),
                          Text('${l['stage']} • ${text(l['city'])}'),
                          const SizedBox(height: 10),
                          ...List.from(
                            l['reasons'] ?? [],
                          ).map((r) => Text('• $r')),
                          const SizedBox(height: 12),
                          Text(
                            text(l['nextAction']),
                            style: TextStyle(
                              color: Theme.of(context).colorScheme.primary,
                              fontWeight: FontWeight.w600,
                            ),
                          ),
                        ],
                      ),
                    ),
                  ),
                ),
                if (list.isNotEmpty)
                  ActionButton(
                    'Prepare AI briefing',
                    () async {
                      if (!await confirm(
                        context,
                        'Send shortlist facts to Gemini?',
                        'Up to 10 accessible lead snippets will be sent to Google Gemini. Usage may incur charges. No outreach or CRM changes will be made.',
                      )) {
                        return;
                      }
                      final r = await api.call(
                        '/api/sales/shortlist/brief',
                        method: 'POST',
                        data: {'allowExternalProcessing': true},
                      );
                      if (context.mounted) {
                        await launch(
                          context,
                          DetailPage('Sales briefing', InfoBlocks(r)),
                        );
                      }
                    },
                    icon: Icons.auto_awesome,
                    tonal: true,
                  ),
                const SizedBox(height: 10),
                Text(
                  text(obj(d)['note']),
                  style: Theme.of(context).textTheme.labelSmall,
                ),
              ],
            );
          },
        ),
        const SizedBox(height: 24),
        OutlinedButton.icon(
          onPressed: () => launch(context, const SalesDeskPage()),
          icon: const Icon(Icons.call_outlined),
          label: const Text('Work all open leads'),
        ),
      ],
    );
  }
}

class SalesDeskPage extends StatefulWidget {
  const SalesDeskPage({super.key});
  @override
  State<SalesDeskPage> createState() => _SalesDeskState();
}

class _SalesDeskState extends State<SalesDeskPage> {
  String filter = 'Open', search = '';
  @override
  Widget build(BuildContext context) => DetailPage(
    'Sales Desk',
    Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const PageTitle(
          'Your conversation desk',
          'Prepare a thoughtful next step using saved evidence.',
        ),
        TextField(
          onChanged: (v) => setState(() => search = v.toLowerCase()),
          decoration: const InputDecoration(
            hintText: 'Business, category or city',
            prefixIcon: Icon(Icons.search),
          ),
        ),
        const SizedBox(height: 10),
        Wrap(
          spacing: 8,
          children: ['Open', 'Due', 'No website', 'Audit gaps']
              .map(
                (v) => ChoiceChip(
                  label: Text(v),
                  selected: filter == v,
                  onSelected: (_) => setState(() => filter = v),
                ),
              )
              .toList(),
        ),
        const SizedBox(height: 14),
        ApiView(
          path: '/api/lead',
          query: {'pageSize': 200},
          builder: (d, _) {
            final list = rows(d).where((l) {
              final b = obj(l['business']), a = obj(b['websiteAnalysis']);
              final stage = (l['status'] as num?)?.toInt() ?? 1;
              final due = DateTime.tryParse(text(l['reminderDate']));
              return stage < 7 &&
                  '${b['name']} ${b['city']} ${b['category']}'
                      .toLowerCase()
                      .contains(search) &&
                  (filter == 'Open' ||
                      filter == 'Due' &&
                          due != null &&
                          !due.isAfter(DateTime.now()) ||
                      filter == 'No website' && text(b['website']).isEmpty ||
                      filter == 'Audit gaps' &&
                          a.isNotEmpty &&
                          (a['hasHttps'] == false ||
                              a['mobileFriendly'] == false));
            }).toList();
            return Column(
              children: [
                ...list.map(
                  (l) => LeadTile(
                    l,
                    onTap: () => launch(
                      context,
                      SalesDraftPage(
                        text(l['id']),
                        text(obj(l['business'])['name']),
                      ),
                    ),
                  ),
                ),
                if (list.isEmpty)
                  const Empty(
                    'No matching open leads',
                    'Adjust the filters or import new opportunities.',
                  ),
              ],
            );
          },
        ),
      ],
    ),
  );
}

class SalesDraftPage extends StatefulWidget {
  const SalesDraftPage(this.id, this.name, {super.key});
  final String id, name;
  @override
  State<SalesDraftPage> createState() => _SalesDraftState();
}

class _SalesDraftState extends State<SalesDraftPage> {
  String exportFormat = 'pdf';
  String kind = 'Message';
  bool consent = false;
  Obj? output;
  final body = TextEditingController();
  String title = '';
  @override
  void dispose() {
    body.dispose();
    super.dispose();
  }

  Future<void> prepare() async {
    final api = AppScope.of(context);
    dynamic data;
    if (kind == 'Message') {
      data = await api.call(
        '/api/assistant/lead-pitch',
        method: 'POST',
        data: {'leadId': widget.id},
      );
    } else if (kind == 'Follow-up') {
      data = await api.call(
        '/api/sales/follow-up',
        method: 'POST',
        data: {'leadId': widget.id, 'allowExternalProcessing': consent},
      );
    } else {
      await editForm(
        context,
        'Proposal terms',
        [
          F(
            'service',
            'Service',
            value: agencyServices.first,
            options: agencyServices,
          ),
          F(
            'scope',
            'Reviewed deliverables and scope',
            required: true,
            min: 10,
            lines: 5,
          ),
          F('amount', 'Quoted amount (optional)', numeric: true),
          F(
            'currency',
            'Currency',
            value: 'INR',
            options: ['INR', 'USD', 'AED', 'EUR', 'GBP'],
          ),
          F('timeline', 'Delivery estimate (optional)'),
          F('terms', 'Payment and other terms (optional)', lines: 3),
        ],
        submit: 'Prepare proposal',
        heading: const Note(
          'Blank prices and dates stay unagreed. Enter only terms you are ready to propose.',
        ),
        save: (v) async {
          final result = await api.call(
            '/api/sales/proposal',
            method: 'POST',
            data: {
              ...v,
              'leadId': widget.id,
              'amount': text(v['amount']).isEmpty
                  ? null
                  : num.tryParse(v['amount']),
              'allowExternalProcessing': consent,
            },
          );
          setOutput(obj(result));
        },
      );
      return;
    }
    setOutput(obj(data));
  }

  void setOutput(Obj data) {
    if (!mounted) return;
    setState(() {
      output = data;
      final draft = obj(data['draft']);
      title = text(
        draft['title'],
        '${kind == 'Message' ? 'Outreach' : kind} for ${widget.name}',
      );
      body.text = kind == 'Message'
          ? text(data['whatsappPitch'])
          : text(draft['body']);
    });
  }

  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return DetailPage(
      'Prepare a conversation',
      Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          PageTitle(
            widget.name,
            'Draft first. Review the facts. Contact the owner yourself.',
          ),
          Wrap(
            spacing: 8,
            children: ['Message', 'Follow-up', 'Proposal']
                .map(
                  (v) => ChoiceChip(
                    label: Text(v),
                    selected: kind == v,
                    onSelected: (_) => setState(() {
                      kind = v;
                      output = null;
                      body.clear();
                    }),
                  ),
                )
                .toList(),
          ),
          if (kind != 'Message')
            Consent(consent, (v) => setState(() => consent = v)),
          const SizedBox(height: 12),
          ActionButton(
            'Prepare ${kind.toLowerCase()}',
            prepare,
            icon: Icons.edit_note,
          ),
          if (output != null) ...[
            const SizedBox(height: 20),
            if (text(output!['warning']).isNotEmpty)
              Note(text(output!['warning'])),
            if (kind == 'Message')
              Panel(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      text(output!['recommendedService']),
                      style: const TextStyle(fontWeight: FontWeight.w800),
                    ),
                    const SizedBox(height: 8),
                    Text(text(output!['salesHook'])),
                    const SizedBox(height: 12),
                    const Text(
                      'Call opener',
                      style: TextStyle(fontWeight: FontWeight.bold),
                    ),
                    Text(text(output!['callOpener'])),
                  ],
                ),
              ),
            TextField(
              controller: body,
              minLines: 7,
              maxLines: 20,
              decoration: InputDecoration(
                labelText: title,
                alignLabelWithHint: true,
              ),
            ),
            CopyText(body.text),
            if (kind == 'Message')
              ExpansionTile(
                title: const Text('Email draft'),
                children: [
                  SelectableText(
                    '${output!['emailSubject']}\n\n${output!['emailBody']}',
                  ),
                  CopyText(
                    '${output!['emailSubject']}\n\n${output!['emailBody']}',
                  ),
                ],
              ),
            if (output!['ai'] != null) Panel(child: InfoBlocks(output!['ai'])),
            ActionButton('Save for review', () async {
              await api.call(
                '/api/reviews',
                method: 'POST',
                data: {
                  'kind': kind == 'Proposal' ? 'proposal' : 'message',
                  'title': title,
                  'body': body.text.trim(),
                  'leadId': widget.id,
                },
              );
              if (context.mounted) {
                toast(context, 'Saved to the review queue. No message sent.');
              }
            }, icon: Icons.fact_check_outlined),
            const SizedBox(height: 10),
            DropdownButtonFormField<String>(
              initialValue: exportFormat,
              decoration: const InputDecoration(labelText: 'Draft file format'),
              items: const [
                DropdownMenuItem(value: 'pdf', child: Text('PDF document')),
                DropdownMenuItem(value: 'html', child: Text('HTML proposal')),
                DropdownMenuItem(value: 'txt', child: Text('Plain text')),
              ],
              onChanged: (v) => setState(() => exportFormat = v ?? 'pdf'),
            ),
            const SizedBox(height: 10),
            ActionButton(
              'Save draft to a file',
              () async {
                await saveDocument(
                  api,
                  '${api.companyName} • $title',
                  'DRAFT FOR REVIEW\n\n${body.text}\n\nConfirm scope, pricing and terms before sending.',
                  'aio-${kind.toLowerCase()}-draft',
                  exportFormat,
                );
              },
              icon: Icons.download,
              tonal: true,
            ),
            if (output!['sources'] != null ||
                obj(output!['draft'])['sources'] != null)
              ExpansionTile(
                title: const Text('Evidence used'),
                children: [
                  InfoBlocks(
                    output!['sources'] ?? obj(output!['draft'])['sources'],
                  ),
                ],
              ),
          ],
          const SizedBox(height: 16),
          OutlinedButton.icon(
            onPressed: () => launch(context, LeadDetail(widget.id)),
            icon: const Icon(Icons.view_kanban_outlined),
            label: const Text('Open CRM'),
          ),
          const Note(
            'Generating or saving a draft does not send a message or change the pipeline stage.',
          ),
        ],
      ),
    );
  }
}

class AssistantPage extends StatefulWidget {
  const AssistantPage({super.key});
  @override
  State<AssistantPage> createState() => _AssistantState();
}

class _AssistantState extends State<AssistantPage> {
  final question = TextEditingController();
  String lead = '';
  bool consent = false;
  Obj? answer;
  @override
  void dispose() {
    question.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return DetailPage(
      'CRM Assistant',
      Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const PageTitle(
            'Ask your workspace',
            'Answers grounded in the records you can access.',
          ),
          ApiView(
            path: '/api/assistant/status',
            cache: false,
            builder: (d, _) => Note(
              obj(d)['available'] == true
                  ? 'Assistant is available • ${text(obj(d)['model'])}'
                  : 'Assistant is currently unavailable. You can still manage your CRM.',
            ),
          ),
          ApiView(
            path: '/api/lead',
            query: {'pageSize': 1000},
            builder: (d, _) => DropdownButtonFormField<String>(
              initialValue: lead,
              isExpanded: true,
              decoration: const InputDecoration(
                labelText: 'Focus on a lead (optional)',
              ),
              items: [
                const DropdownMenuItem(
                  value: '',
                  child: Text('Accessible workspace records'),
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
              onChanged: (v) => setState(() => lead = v ?? ''),
            ),
          ),
          const SizedBox(height: 14),
          TextField(
            controller: question,
            minLines: 4,
            maxLines: 8,
            decoration: const InputDecoration(
              labelText: 'Your question',
              hintText: 'What saved website evidence is available?',
            ),
          ),
          Consent(consent, (v) => setState(() => consent = v)),
          ActionButton(
            'Ask assistant',
            () async {
              if (question.text.trim().length < 3) {
                throw ApiFailure(
                  'Enter a question of at least three characters.',
                );
              }
              final r = obj(
                await api.call(
                  '/api/assistant/ask',
                  method: 'POST',
                  data: {
                    'question': question.text.trim(),
                    'allowExternalProcessing': consent,
                    'leadId': lead.isEmpty ? null : lead,
                  },
                ),
              );
              if (mounted) setState(() => answer = r);
            },
            enabled: consent,
            icon: Icons.auto_awesome,
          ),
          if (answer != null) ...[
            const SizedBox(height: 20),
            Panel(
              child: SelectableText(
                text(answer!['answer'] ?? answer!['summary']),
              ),
            ),
            CopyText(text(answer!['answer'] ?? answer!['summary'])),
            ExpansionTile(
              title: const Text('Cited sources'),
              children: [InfoBlocks(answer!['sources'])],
            ),
            if (answer!['limitations'] != null)
              InfoBlocks(answer!['limitations']),
          ],
        ],
      ),
    );
  }
}
