import 'dart:convert';
import 'dart:math' as math;
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'core.dart';
import 'ui.dart';
import 'crm.dart';
import 'sales.dart';
import 'reviews.dart';
import 'discovery.dart';

class FollowupsScreen extends StatefulWidget {
  const FollowupsScreen({super.key, this.clients = false});
  final bool clients;
  @override
  State<FollowupsScreen> createState() => _FollowupsState();
}

class _FollowupsState extends State<FollowupsScreen> {
  bool due = true;
  int page = 1;
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        PageTitle(
          widget.clients ? 'Your clients' : 'Keep the conversation moving',
          widget.clients
              ? 'Accounts you have won.'
              : 'Every follow-up has a date, a person, and a clear next step.',
        ),
        if (!widget.clients)
          SwitchListTile(
            contentPadding: EdgeInsets.zero,
            title: const Text('Due reminders only'),
            value: due,
            onChanged: (v) => setState(() {
              due = v;
              page = 1;
            }),
          ),
        ApiView(
          path: '/api/workspace/accounts',
          query: {
            'view': widget.clients ? 'clients' : 'followups',
            'dueOnly': widget.clients ? false : due,
            'page': page,
            'pageSize': 25,
          },
          builder: (d, _) {
            final items = rows(obj(d)['items']);
            return Column(
              children: [
                if (items.isEmpty)
                  Empty(
                    widget.clients
                        ? 'No won clients yet'
                        : 'You’re all caught up',
                    widget.clients
                        ? 'Move a won deal to the Won stage in CRM.'
                        : 'Set a reminder on a CRM lead to add it here.',
                  ),
                ...items.map(
                  (l) => Panel(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        ListTile(
                          contentPadding: EdgeInsets.zero,
                          title: Text(
                            text(l['name']),
                            style: const TextStyle(fontWeight: FontWeight.w800),
                          ),
                          subtitle: Text(
                            '${text(l['category'])} • ${text(l['city'])}',
                          ),
                          trailing: const Icon(Icons.chevron_right),
                          onTap: () =>
                              launch(context, LeadDetail(text(l['id']))),
                        ),
                        ChipLabel(date(l['reminderDate']), color: gold),
                        const SizedBox(height: 12),
                        Wrap(
                          spacing: 8,
                          runSpacing: 8,
                          children: [
                            if (text(l['phone']).isNotEmpty)
                              OutlinedButton.icon(
                                onPressed: () => api.open('tel:${l['phone']}'),
                                icon: const Icon(Icons.call_outlined),
                                label: const Text('Call'),
                              ),
                            OutlinedButton.icon(
                              onPressed: () => editForm(
                                context,
                                'Reschedule follow-up',
                                [
                                  F(
                                    'reminderDate',
                                    'Date and time',
                                    value: text(l['reminderDate']),
                                    dateTime: true,
                                    required: true,
                                  ),
                                ],
                                save: (v) => api
                                    .call(
                                      '/api/lead/${l['id']}/reminder',
                                      method: 'PUT',
                                      data: v,
                                    )
                                    .then((_) {}),
                              ),
                              icon: const Icon(Icons.event_outlined),
                              label: const Text('Reschedule'),
                            ),
                            TextButton(
                              onPressed: () async {
                                if (!await confirm(
                                  context,
                                  'Clear this reminder?',
                                  'The lead stays in your CRM.',
                                )) {
                                  return;
                                }
                                try {
                                  await api.call(
                                    '/api/lead/${l['id']}/reminder',
                                    method: 'PUT',
                                    data: {'reminderDate': null},
                                  );
                                } catch (e) {
                                  if (context.mounted) {
                                    toast(context, e.toString());
                                  }
                                }
                              },
                              child: const Text('Clear reminder'),
                            ),
                          ],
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
                      onPressed: page * 25 < (obj(d)['total'] as num? ?? 0)
                          ? () => setState(() => page++)
                          : null,
                      child: const Text('Next'),
                    ),
                  ],
                ),
              ],
            );
          },
        ),
      ],
    );
  }
}

class OverviewPage extends StatelessWidget {
  const OverviewPage({super.key});
  @override
  Widget build(BuildContext context) => DetailPage(
    'Overview',
    ApiView(
      path: '/api/lead/summary',
      builder: (d, _) {
        final s = obj(d), counts = obj(s['pipelineCounts']);
        final total = (s['totalLeads'] as num? ?? 0).toDouble();
        return Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            const PageTitle(
              'Your business at a glance',
              'Recorded CRM activity for the selected workspace.',
            ),
            Stats({
              'Discovered businesses': s['totalBusinesses'],
              'CRM leads': s['totalLeads'],
              'New leads': s['newLeads'],
              'Meetings': s['meetings'],
              'Proposals': s['proposals'],
              'Clients': s['clients'],
            }),
            Panel(
              child: Column(
                children: [
                  SizedBox(
                    height: 180,
                    width: 180,
                    child: CustomPaint(
                      painter: PipelinePainter(
                        List.generate(
                          8,
                          (i) => (counts['${i + 1}'] as num? ?? 0).toDouble(),
                        ),
                      ),
                      child: Center(
                        child: Text(
                          total.toInt().toString(),
                          style: Theme.of(context).textTheme.displaySmall
                              ?.copyWith(fontWeight: FontWeight.w800),
                        ),
                      ),
                    ),
                  ),
                  const SizedBox(height: 24),
                  ...List.generate(8, (i) {
                    final value = (counts['${i + 1}'] as num? ?? 0).toDouble();
                    return Padding(
                      padding: const EdgeInsets.only(bottom: 14),
                      child: Column(
                        children: [
                          Row(
                            children: [
                              Expanded(child: Text(stages[i + 1])),
                              Text(value.toInt().toString()),
                            ],
                          ),
                          const SizedBox(height: 6),
                          LinearProgressIndicator(
                            value: total == 0 ? 0 : value / total,
                            minHeight: 7,
                            borderRadius: BorderRadius.circular(8),
                            color: PipelinePainter.colors[i],
                          ),
                        ],
                      ),
                    );
                  }),
                ],
              ),
            ),
          ],
        );
      },
    ),
  );
}

class PipelinePainter extends CustomPainter {
  PipelinePainter(this.values);
  final List<double> values;
  static const colors = [
    Color(0xff6474ce),
    Color(0xff438ad6),
    Color(0xff35a6bc),
    Color(0xffce9d42),
    Color(0xffc275a5),
    Color(0xff8e73c4),
    teal,
    Color(0xffc76b65),
  ];
  @override
  void paint(Canvas canvas, Size size) {
    final rect = Rect.fromLTWH(14, 14, size.width - 28, size.height - 28);
    final paint = Paint()
      ..style = PaintingStyle.stroke
      ..strokeWidth = 22;
    final total = values.fold(0.0, (a, b) => a + b);
    if (total == 0) {
      canvas.drawArc(
        rect,
        0,
        math.pi * 2,
        false,
        paint..color = Colors.grey.withValues(alpha: .2),
      );
      return;
    }
    double start = -math.pi / 2;
    for (int i = 0; i < values.length; i++) {
      final arc = values[i] / total * math.pi * 2;
      canvas.drawArc(rect, start, arc, false, paint..color = colors[i]);
      start += arc;
    }
  }

  @override
  bool shouldRepaint(PipelinePainter old) =>
      old.values.toString() != values.toString();
}

class InsightsPage extends StatelessWidget {
  const InsightsPage({super.key});
  @override
  Widget build(BuildContext context) => DetailPage(
    'Sales insights',
    ApiView(
      path: '/api/workbench/insights',
      builder: (d, _) {
        final s = obj(d);
        Widget leadRows(String title, dynamic data) => Panel(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                title,
                style: Theme.of(
                  context,
                ).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold),
              ),
              if (rows(data).isEmpty)
                const Padding(
                  padding: EdgeInsets.only(top: 10),
                  child: Text('No matching records.'),
                ),
              ...rows(data).map(
                (l) => ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: Text(text(l['name'])),
                  subtitle: Text(text(l['reason'])),
                  trailing: const Icon(Icons.chevron_right),
                  onTap: () => launch(context, LeadDetail(text(l['id']))),
                ),
              ),
            ],
          ),
        );
        return Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            const PageTitle(
              'Know what needs attention',
              'Recorded deal health and agreement facts, without guessed revenue.',
            ),
            Stats({
              'Open': s['openLeads'],
              'Won': s['won'],
              'Lost': s['lost'],
              'Missing contact': s['missingContact'],
            }),
            leadRows('Stalled conversations', s['stalled']),
            leadRows('Missing a next step', s['missingNextStep']),
            Panel(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  const Text(
                    'Possible duplicates',
                    style: TextStyle(fontWeight: FontWeight.bold),
                  ),
                  if (rows(s['duplicates']).isEmpty)
                    const Text('No matching groups.'),
                  ...rows(s['duplicates']).map(
                    (g) => ExpansionTile(
                      title: Text(text(g['match'])),
                      subtitle: Text(text(g['action'])),
                      children: rows(g['leads'])
                          .map(
                            (l) => ListTile(
                              title: Text(text(l['name'])),
                              onTap: () =>
                                  launch(context, LeadDetail(text(l['id']))),
                            ),
                          )
                          .toList(),
                    ),
                  ),
                ],
              ),
            ),
            Panel(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Text(
                    'Recorded agreements & renewals',
                    style: TextStyle(fontWeight: FontWeight.bold),
                  ),
                  const SizedBox(height: 12),
                  if (rows(s['values']).isEmpty)
                    const Text('No reviewed agreement values recorded.'),
                  ...rows(s['values']).map(
                    (v) => Text(
                      '${v['currency']} ${v['recordedValue']} • ${v['records']} reviewed records',
                    ),
                  ),
                  ...rows(s['renewals']).map(
                    (r) => ListTile(
                      title: Text('Renewal • ${date(r['renewalDate'])}'),
                      subtitle: Text(text(r['action'])),
                      onTap: () =>
                          launch(context, LeadDetail(text(r['leadId']))),
                    ),
                  ),
                ],
              ),
            ),
            Note(text(obj(s['forecasting'])['reason'])),
            Note(text(s['connections'])),
          ],
        );
      },
    ),
  );
}

class RecordsPage extends StatefulWidget {
  const RecordsPage(this.kind, {super.key});
  final String kind;
  @override
  State<RecordsPage> createState() => _RecordsState();
}

class _RecordsState extends State<RecordsPage> {
  int page = 1;
  bool imports = false;
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    final searches = widget.kind == 'searches';
    return DetailPage(
      searches ? 'Search history' : 'Account activity',
      Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          if (!searches)
            SwitchListTile(
              title: const Text('Discovery imports only'),
              value: imports,
              onChanged: (v) => setState(() {
                imports = v;
                page = 1;
              }),
            ),
          ApiView(
            path: '/api/workspace/${widget.kind}',
            query: {
              'page': page,
              'pageSize': 25,
              if (!searches) 'importsOnly': imports,
            },
            builder: (d, _) {
              final list = rows(obj(d)['items']);
              return Column(
                children: [
                  if (list.isEmpty)
                    const Empty(
                      'No records yet',
                      'Your activity will appear here as you use the workspace.',
                    ),
                  ...list.map(
                    (r) => Panel(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          Text(
                            searches ? text(r['category']) : text(r['name']),
                            style: const TextStyle(fontWeight: FontWeight.w800),
                          ),
                          const SizedBox(height: 8),
                          if (searches)
                            Text(
                              '${r['resultsCount']} results • ${r['radius']} km\n${r['latitude']}, ${r['longitude']}',
                            )
                          else
                            Text(
                              '${label(text(r['actionType']))}\n${timelineDetails(text(r['details']))}',
                            ),
                          const SizedBox(height: 8),
                          Text(date(r['createdAt'])),
                          if (!searches)
                            TextButton(
                              onPressed: () => launch(
                                context,
                                LeadDetail(text(r['leadId'])),
                              ),
                              child: const Text('Open client'),
                            ),
                          if (searches)
                            Row(
                              children: [
                                TextButton(
                                  onPressed: () => launch(
                                    context,
                                    DetailPage(
                                      'Map search',
                                      DiscoveryScreen(
                                        mode: 'map',
                                        initialCategory: text(r['category']),
                                        initialLatitude: (r['latitude'] as num)
                                            .toDouble(),
                                        initialLongitude:
                                            (r['longitude'] as num).toDouble(),
                                        initialRadius: (r['radius'] as num)
                                            .toDouble()
                                            .clamp(1, 30),
                                      ),
                                    ),
                                  ),
                                  child: const Text('Open map search'),
                                ),
                                const Spacer(),
                                IconButton(
                                  tooltip: 'Delete search history',
                                  onPressed: () async {
                                    if (!await confirm(
                                      context,
                                      'Delete this search history entry?',
                                      'This removes only the saved search history entry.',
                                    )) {
                                      return;
                                    }
                                    try {
                                      await api.call(
                                        '/api/searchhistory/${r['id']}',
                                        method: 'DELETE',
                                      );
                                    } catch (e) {
                                      if (context.mounted) {
                                        toast(context, e.toString());
                                      }
                                    }
                                  },
                                  icon: const Icon(Icons.delete_outline),
                                ),
                              ],
                            ),
                        ],
                      ),
                    ),
                  ),
                  Row(
                    mainAxisAlignment: MainAxisAlignment.spaceBetween,
                    children: [
                      TextButton(
                        onPressed: page > 1
                            ? () => setState(() => page--)
                            : null,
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
              );
            },
          ),
        ],
      ),
    );
  }
}

class AdminPage extends StatelessWidget {
  const AdminPage({super.key});
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    if (!api.admin) {
      return const DetailPage(
        'Administration',
        Note('Administrator access is required.'),
      );
    }
    return DetailPage(
      'Admin Center',
      Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const PageTitle(
            'Workspace administration',
            'Service health, user roles and queued maintenance.',
          ),
          ApiView(
            path: '/api/admin/health',
            cache: false,
            builder: (d, _) => Panel(child: InfoBlocks(d)),
          ),
          ActionButton('Queue lead refresh', () async {
            if (!await confirm(
              context,
              'Refresh saved leads?',
              'This queues the server’s lead-refresh job. It may take a few minutes.',
            )) {
              return;
            }
            await api.call('/api/admin/refresh-leads', method: 'POST');
            if (context.mounted) toast(context, 'Lead refresh queued.');
          }, icon: Icons.refresh),
          const SizedBox(height: 16),
          ApiView(
            path: '/api/admin/users',
            cache: false,
            builder: (d, _) => Column(
              children: rows(d)
                  .map(
                    (u) => Panel(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          Text(
                            '${u['firstName']} ${u['lastName']}',
                            style: const TextStyle(fontWeight: FontWeight.bold),
                          ),
                          Text(text(u['email'])),
                          Text(
                            '${u['role']} • ${text(u['companySlug'], 'Main workspace')}',
                          ),
                          TextButton.icon(
                            onPressed: () => editForm(
                              context,
                              'Change user role',
                              [
                                F(
                                  'role',
                                  'Role',
                                  value: text(u['role']),
                                  options: ['User', 'Admin'],
                                ),
                              ],
                              heading: const Note(
                                'This changes the user’s permissions. Their current session may need to sign in again.',
                              ),
                              save: (v) async {
                                if (!await confirm(
                                  context,
                                  'Update this user’s role?',
                                  'Set ${u['firstName']} to ${v['role']}?',
                                )) {
                                  throw ApiFailure('Role change cancelled.');
                                }
                                await api.call(
                                  '/api/admin/users/${u['id']}/role',
                                  method: 'PUT',
                                  data: jsonEncode(v['role']),
                                );
                              },
                            ),
                            icon: const Icon(Icons.manage_accounts_outlined),
                            label: const Text('Change role'),
                          ),
                        ],
                      ),
                    ),
                  )
                  .toList(),
            ),
          ),
          ExpansionTile(
            title: const Text('Recent server logs'),
            children: [
              ApiView(
                path: '/api/admin/logs',
                cache: false,
                builder: (d, _) => Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Text(text(obj(d)['fileName'])),
                    SelectableText(
                      (obj(d)['lines'] as List? ?? []).join('\n'),
                      style: const TextStyle(
                        fontFamily: 'monospace',
                        fontSize: 11,
                      ),
                    ),
                  ],
                ),
              ),
            ],
          ),
          for (final entry in {
            'operations': 'Operations',
            'quality': 'Data quality',
          }.entries)
            ExpansionTile(
              title: Text(entry.value),
              children: [
                ApiView(
                  path: '/api/workspace/${entry.key}',
                  cache: false,
                  builder: (d, _) => InfoBlocks(d),
                ),
              ],
            ),
        ],
      ),
    );
  }
}

class ReportsPage extends StatelessWidget {
  const ReportsPage({super.key});
  @override
  Widget build(BuildContext context) => DetailPage(
    'Sales reports',
    ApiView(
      path: '/api/workspace/reports',
      builder: (d, _) {
        final r = obj(d);
        return Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            const PageTitle(
              'Your sales records',
              'Counts and service opportunities from accessible CRM facts.',
            ),
            Stats({
              'CRM leads': r['totalLeads'],
              'Open': r['openLeads'],
              'Won': r['won'],
              'Overdue': r['overdue'],
            }),
            Panel(
              child: Column(
                children: rows(r['stages'])
                    .map(
                      (s) => ListTile(
                        title: Text(label(text(s['name']))),
                        trailing: ChipLabel(text(s['count'])),
                      ),
                    )
                    .toList(),
              ),
            ),
            Panel(
              child: Column(
                children: rows(r['services'])
                    .map(
                      (s) => ListTile(
                        title: Text(label(text(s['service']))),
                        subtitle: Text(
                          '${s['candidates']} potential fits • ${s['qualified']} qualified',
                        ),
                      ),
                    )
                    .toList(),
              ),
            ),
            Note(text(r['note'])),
            Text('Discovery imports: ${r['discoveryImports']}'),
          ],
        );
      },
    ),
  );
}

class SettingsScreen extends StatelessWidget {
  const SettingsScreen({super.key});
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return DetailPage(
      'Settings',
      Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          PageTitle(
            '${api.session?['firstName']} ${api.session?['lastName']}',
            text(api.session?['email']),
          ),
          Panel(
            child: Column(
              children: [
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: Text(api.companyName),
                  subtitle: Text('${api.session?['role']} account'),
                  leading: const Icon(Icons.business_outlined),
                ),
                SwitchListTile(
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Dark appearance'),
                  value: api.dark,
                  onChanged: (_) => api.toggleTheme(),
                ),
                if (api.mainAdmin)
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Switch company'),
                    leading: const Icon(Icons.swap_horiz),
                    trailing: const Icon(Icons.chevron_right),
                    onTap: () async {
                      await api.chooseWorkspace();
                    },
                  ),
              ],
            ),
          ),
          const Panel(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Stay signed in',
                  style: TextStyle(fontWeight: FontWeight.bold),
                ),
                SizedBox(height: 10),
                Text(
                  'Encrypted credentials are kept on this device. The app renews its session automatically when needed and when it resumes. A temporary network failure does not erase your sign-in.',
                ),
                SizedBox(height: 10),
                Text(
                  'The current server issues rotating refresh tokens valid for 7 days. Reopen the app online before the refresh token expires. Revoked credentials or a server session expiry require a new sign-in.',
                ),
              ],
            ),
          ),
          ActionButton(
            'Check connection',
            () async {
              await api.call('/api/auth/me', cache: false);
              if (context.mounted) {
                toast(context, 'Connected. Your session is active.');
              }
            },
            tonal: true,
            icon: Icons.cloud_done_outlined,
          ),
          const SizedBox(height: 14),
          ActionButton(
            'Sign out',
            () async {
              if (!await confirm(
                context,
                'Sign out of this device?',
                'Your saved CRM records remain on the server.',
              )) {
                return;
              }
              await api.logout();
            },
            tonal: true,
            icon: Icons.logout,
          ),
          const SizedBox(height: 24),
          const Text('AIO LeadFlow Native • 2.0.2', textAlign: TextAlign.center),
          const SizedBox(height: 10),
          TextButton(
            onPressed: () => showLicensePage(
              context: context,
              applicationName: 'AIO LeadFlow',
              applicationVersion: '2.0.2',
            ),
            child: const Text('Open-source licenses'),
          ),
        ],
      ),
    );
  }
}

class MoreScreen extends StatelessWidget {
  const MoreScreen({super.key});
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    Widget item(String title, String hint, IconData icon, Widget page) => Panel(
      padding: 4,
      child: ListTile(
        leading: Icon(icon, color: Theme.of(context).colorScheme.primary),
        title: Text(title, style: const TextStyle(fontWeight: FontWeight.w700)),
        subtitle: Text(hint),
        trailing: const Icon(Icons.chevron_right),
        onTap: () => launch(context, page),
      ),
    );
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const PageTitle(
          'Your workspace tools',
          'Everything you need, organised for your phone.',
        ),
        item(
          'Sales Desk',
          'Work your open conversations',
          Icons.call_outlined,
          const SalesDeskPage(),
        ),
        item(
          'Overview',
          'Pipeline totals and stage chart',
          Icons.donut_large,
          const OverviewPage(),
        ),
        item(
          'Find leads',
          'Ranked business discovery',
          Icons.travel_explore,
          const DetailPage('Find leads', DiscoveryScreen()),
        ),
        item(
          'Map search',
          'Native map and nearby businesses',
          Icons.map_outlined,
          const DetailPage('Map search', DiscoveryScreen(mode: 'map')),
        ),
        item(
          'Saved businesses',
          'Browse provider listings',
          Icons.storefront_outlined,
          const DetailPage(
            'Saved businesses',
            DiscoveryScreen(mode: 'library'),
          ),
        ),
        item(
          'Clients',
          'Accounts you have won',
          Icons.groups_outlined,
          const DetailPage('Clients', FollowupsScreen(clients: true)),
        ),
        item(
          'CRM Assistant',
          'Ask questions about saved facts',
          Icons.auto_awesome,
          const AssistantPage(),
        ),
        item(
          'Lead qualification',
          'Service-fit evidence and actual outcomes',
          Icons.verified_outlined,
          const QualificationPage(),
        ),
        item(
          'AI Workbench',
          'Prepare, translate and review',
          Icons.psychology_outlined,
          const WorkbenchPage(),
        ),
        item(
          'Review queue',
          'Review drafts and apply changes',
          Icons.fact_check_outlined,
          const ReviewPage(),
        ),
        item(
          'Company knowledge',
          'Services, portfolio and terms',
          Icons.menu_book_outlined,
          const KnowledgePage(),
        ),
        item(
          'Sales insights',
          'Deal health and next steps',
          Icons.insights,
          const InsightsPage(),
        ),
        item(
          'Sales reports',
          'Recorded counts and opportunities',
          Icons.bar_chart,
          const ReportsPage(),
        ),
        item(
          'Import and export',
          'Excel clients and CRM files',
          Icons.import_export,
          const ImportExportPage(),
        ),
        item(
          'Activity',
          'A chronological account history',
          Icons.history,
          const RecordsPage('activity'),
        ),
        item(
          'Search history',
          'Saved business discovery runs',
          Icons.manage_search,
          const RecordsPage('searches'),
        ),
        item(
          'Training guide',
          'Learn each module with examples',
          Icons.school_outlined,
          const TrainingPage(),
        ),
        if (api.admin)
          item(
            'Admin Center',
            'User roles, health and operations',
            Icons.admin_panel_settings_outlined,
            const AdminPage(),
          ),
        item(
          'Settings',
          'Appearance, session and sign-out',
          Icons.settings_outlined,
          const SettingsScreen(),
        ),
      ],
    );
  }
}

class TrainingPage extends StatefulWidget {
  const TrainingPage({super.key});
  @override
  State<TrainingPage> createState() => _TrainingState();
}

class _TrainingState extends State<TrainingPage> {
  Obj? guide;
  String search = '';
  String? error;
  @override
  void initState() {
    super.initState();
    rootBundle
        .loadString('assets/training-guide.json')
        .then((v) {
          if (mounted) setState(() => guide = obj(jsonDecode(v)));
        })
        .catchError((Object e) {
          if (mounted) {
            setState(() => error = 'Could not load the bundled guide.');
          }
        });
  }

  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return DetailPage(
      'Training guide',
      Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const PageTitle(
            'Learn by doing',
            'Native instructions, practical examples, and reference screenshots.',
          ),
          const Note(
            'All example records and screenshot data are fictional training fixtures. Reference screenshots show the website; the app’s native layout is different. Reading the guide changes no CRM data.',
          ),
          TextField(
            decoration: const InputDecoration(
              hintText: 'Search a module or action',
              prefixIcon: Icon(Icons.search),
            ),
            onChanged: (v) => setState(() => search = v.toLowerCase()),
          ),
          const SizedBox(height: 14),
          if (guide == null && error == null)
            const Center(child: CircularProgressIndicator()),
          if (error != null) Note(error!, error: true),
          if (guide != null) ...[
            ...rows(guide!['modules'])
                .where(
                  (m) => '${m['name']} ${m['body']}'.toLowerCase().contains(
                    search,
                  ),
                )
                .map(
                  (m) => Panel(
                    padding: 4,
                    child: ListTile(
                      title: Text(text(m['name'])),
                      subtitle: Text(
                        '${(m['steps'] as List? ?? []).length} practical steps',
                      ),
                      trailing: const Icon(Icons.chevron_right),
                      onTap: () => launch(context, TrainingModule(m, guide!)),
                    ),
                  ),
                ),
            ExpansionTile(
              title: const Text('Example scenarios'),
              children: rows(guide!['scenarios'])
                  .where((s) => s['company'] == api.companyName)
                  .map((s) => Panel(child: InfoBlocks(s)))
                  .toList(),
            ),
            ExpansionTile(
              title: const Text('Practice tasks'),
              children: rows(
                guide!['tasks'],
              ).map((t) => Panel(child: InfoBlocks(t))).toList(),
            ),
            for (final ext in ['json', 'csv'])
              Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: ActionButton(
                  'Save test scenarios ${ext.toUpperCase()}',
                  () => api.download(
                    '/training-assets/test-data.$ext',
                    'test-data.$ext',
                    ext == 'json' ? 'application/json' : 'text/csv',
                  ),
                  icon: Icons.download,
                  tonal: true,
                ),
              ),
            ActionButton(
              'Save example proposal',
              () => api.download(
                '/training-assets/${api.company}-test-proposal.html',
                '${api.company}-test-proposal.html',
                'text/html',
              ),
              icon: Icons.download,
              tonal: true,
            ),
          ],
        ],
      ),
    );
  }
}

class TrainingModule extends StatelessWidget {
  const TrainingModule(this.module, this.guide, {super.key});
  final Obj module, guide;
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    final steps = List.from(module['steps'] ?? []);
    final keys = List.from(module['keys'] ?? []);
    return DetailPage(
      text(module['name']),
      Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Panel(
            child: SelectableText(text(module['body']).replaceAll('**', '')),
          ),
          ...List.generate(
            steps.length,
            (i) => Panel(
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  CircleAvatar(radius: 16, child: Text('${i + 1}')),
                  const SizedBox(width: 12),
                  Expanded(child: Text(text(steps[i]))),
                ],
              ),
            ),
          ),
          Note(text(obj(module['samples'])[api.company])),
          ...rows(guide['captures'])
              .where(
                (c) => c['company'] == api.company && keys.contains(c['key']),
              )
              .map(
                (c) => Panel(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Text(
                        text(c['title']),
                        style: const TextStyle(fontWeight: FontWeight.w800),
                      ),
                      const SizedBox(height: 12),
                      GestureDetector(
                        onTap: () => launch(
                          context,
                          Scaffold(
                            appBar: AppBar(
                              title: const Text('Training reference'),
                            ),
                            body: InteractiveViewer(
                              minScale: .5,
                              maxScale: 5,
                              child: Center(
                                child: Image.network(
                                  '$origin/training-assets/screenshots/${c['file']}',
                                  errorBuilder: (_, e, s) => const Text(
                                    'Image unavailable. Reconnect and retry.',
                                  ),
                                ),
                              ),
                            ),
                          ),
                        ),
                        child: Image.network(
                          '$origin/training-assets/screenshots/${c['file']}',
                          errorBuilder: (_, e, s) => const Note(
                            'Screenshot unavailable while offline. The training steps above are bundled on your phone.',
                          ),
                        ),
                      ),
                      const SizedBox(height: 8),
                      Text(text(c['note'])),
                    ],
                  ),
                ),
              ),
        ],
      ),
    );
  }
}
