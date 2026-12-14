import 'package:flutter/material.dart';
import 'core.dart';
import 'ui.dart';
import 'discovery.dart';
import 'sales.dart';
import 'workspace.dart';

class DashboardScreen extends StatelessWidget {
  const DashboardScreen({super.key});
  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    children: [
      Align(
        alignment: Alignment.centerRight,
        child: TextButton.icon(
          onPressed: () => launch(context, const OverviewPage()),
          icon: const Icon(Icons.donut_large_outlined),
          label: const Text('Overview'),
        ),
      ),
      const HomeScreen(),
    ],
  );
}

class FindLeadsScreen extends StatefulWidget {
  const FindLeadsScreen({super.key});
  @override
  State<FindLeadsScreen> createState() => _FindLeadsState();
}

class _FindLeadsState extends State<FindLeadsScreen> {
  String mode = 'find';
  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    children: [
      const PageTitle(
        'Find leads',
        'Search, explore the map, or review daily opportunities.',
      ),
      Wrap(
        spacing: 8,
        runSpacing: 4,
        children: [
          for (final option in const {
            'find': 'Search',
            'map': 'Map',
            'daily': 'Daily leads',
            'library': 'Saved businesses',
          }.entries)
            ChoiceChip(
              label: Text(option.value),
              selected: mode == option.key,
              onSelected: (_) => setState(() => mode = option.key),
            ),
        ],
      ),
      const SizedBox(height: 16),
      DiscoveryScreen(key: ValueKey(mode), mode: mode),
    ],
  );
}
