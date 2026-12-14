import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'core.dart';
import 'ui.dart';
import 'crm.dart';
import 'navigation.dart';
import 'reviews.dart';
import 'workspace.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  final api = Api();
  runApp(FinderApp(api: api));
  unawaited(api.initialize());
}

class FinderApp extends StatefulWidget {
  const FinderApp({super.key, required this.api});
  final Api api;
  @override
  State<FinderApp> createState() => _FinderAppState();
}

class _FinderAppState extends State<FinderApp> with WidgetsBindingObserver {
  Timer? timer;
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    timer = Timer.periodic(const Duration(minutes: 1), (_) => renew());
  }

  void renew() {
    if (widget.api.signedIn) {
      unawaited(widget.api.ensureSession().catchError((Object _) {}));
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) renew();
  }

  @override
  void dispose() {
    timer?.cancel();
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AppScope(
    api: widget.api,
    child: AnimatedBuilder(
      animation: widget.api,
      builder: (context, _) {
        final api = widget.api;
        return MaterialApp(
          key: ValueKey('${api.session?['id']}:${api.company}:${api.ready}'),
          title: 'AIO LeadFlow',
          debugShowCheckedModeBanner: false,
          theme: appTheme(false),
          darkTheme: appTheme(true),
          themeMode: api.dark ? ThemeMode.dark : ThemeMode.light,
          home: !api.ready
              ? const SplashScreen()
              : !api.signedIn
              ? const LoginScreen()
              : api.company == null && api.mainAdmin
              ? const CompanyScreen()
              : const NativeShell(),
        );
      },
    ),
  );
}

class SplashScreen extends StatelessWidget {
  const SplashScreen({super.key});
  @override
  Widget build(BuildContext context) => Scaffold(
    backgroundColor: const Color(0xff173f38),
    body: Center(
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Image.asset('assets/logo.png', height: 108, width: 108),
          const SizedBox(height: 24),
          const Text(
            'AIO LeadFlow',
            style: TextStyle(
              color: Colors.white,
              fontSize: 34,
              fontWeight: FontWeight.w800,
              letterSpacing: -1,
            ),
          ),
          const SizedBox(height: 8),
          const Text(
            'Your next opportunity, closer.',
            style: TextStyle(color: Colors.white70),
          ),
          const SizedBox(height: 32),
          const SizedBox(
            width: 24,
            height: 24,
            child: CircularProgressIndicator(color: gold, strokeWidth: 2),
          ),
        ],
      ),
    ),
  );
}

class LoginScreen extends StatefulWidget {
  const LoginScreen({super.key});
  @override
  State<LoginScreen> createState() => _LoginState();
}

class _LoginState extends State<LoginScreen> {
  final email = TextEditingController(), password = TextEditingController();
  final form = GlobalKey<FormState>();
  bool hidden = true;
  @override
  void dispose() {
    email.dispose();
    password.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return Scaffold(
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 480),
              child: AutofillGroup(
                child: Form(
                  key: form,
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Row(
                        children: [
                          Image.asset('assets/logo.png', width: 60, height: 60),
                          const SizedBox(width: 12),
                          const Expanded(
                            child: Text(
                              'AIO LeadFlow',
                              style: TextStyle(
                                fontSize: 24,
                                fontWeight: FontWeight.w800,
                              ),
                            ),
                          ),
                          IconButton(
                            tooltip: 'Change theme',
                            onPressed: api.toggleTheme,
                            icon: Icon(
                              api.dark
                                  ? Icons.light_mode_outlined
                                  : Icons.dark_mode_outlined,
                            ),
                          ),
                        ],
                      ),
                      const SizedBox(height: 42),
                      Text(
                        'Good conversations.\nBetter business.',
                        style: Theme.of(context).textTheme.displaySmall
                            ?.copyWith(
                              fontWeight: FontWeight.w800,
                              letterSpacing: -1.7,
                            ),
                      ),
                      const SizedBox(height: 14),
                      const Text(
                        'Your leads, team and sales pipeline — made for your phone.',
                      ),
                      const SizedBox(height: 30),
                      Panel(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.stretch,
                          children: [
                            Text(
                              'Welcome back',
                              style: Theme.of(context).textTheme.titleLarge
                                  ?.copyWith(fontWeight: FontWeight.bold),
                            ),
                            const SizedBox(height: 20),
                            TextFormField(
                              controller: email,
                              autofillHints: const [AutofillHints.username],
                              keyboardType: TextInputType.emailAddress,
                              textInputAction: TextInputAction.next,
                              decoration: const InputDecoration(
                                labelText: 'Work email',
                                prefixIcon: Icon(Icons.alternate_email),
                              ),
                              validator: (v) => v == null || !v.contains('@')
                                  ? 'Enter your work email'
                                  : null,
                            ),
                            const SizedBox(height: 14),
                            TextFormField(
                              controller: password,
                              autofillHints: const [AutofillHints.password],
                              obscureText: hidden,
                              decoration: InputDecoration(
                                labelText: 'Password',
                                prefixIcon: const Icon(Icons.lock_outline),
                                suffixIcon: IconButton(
                                  tooltip: hidden
                                      ? 'Show password'
                                      : 'Hide password',
                                  onPressed: () =>
                                      setState(() => hidden = !hidden),
                                  icon: Icon(
                                    hidden
                                        ? Icons.visibility_outlined
                                        : Icons.visibility_off_outlined,
                                  ),
                                ),
                              ),
                              validator: (v) => (v ?? '').isEmpty
                                  ? 'Enter your password'
                                  : null,
                            ),
                            const SizedBox(height: 22),
                            ActionButton('Sign in', () async {
                              if (!form.currentState!.validate()) return;
                              await api.login(email.text, password.text);
                              TextInput.finishAutofillContext(shouldSave: true);
                            }, icon: Icons.login),
                            const SizedBox(height: 16),
                            const Text(
                              'Stay signed in securely. Your session renews automatically while you use the app.',
                              style: TextStyle(fontSize: 12),
                            ),
                          ],
                        ),
                      ),
                      const SizedBox(height: 24),
                      const Text(
                        'Neoriz Solutions • Emblingo Technologies',
                        textAlign: TextAlign.center,
                        style: TextStyle(fontSize: 12),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class CompanyScreen extends StatelessWidget {
  const CompanyScreen({super.key});
  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    return Scaffold(
      appBar: AppBar(
        title: const Text('Your workspace'),
        actions: [
          IconButton(
            tooltip: 'Sign out',
            onPressed: api.logout,
            icon: const Icon(Icons.logout),
          ),
        ],
      ),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(24),
          children: [
            const PageTitle(
              'Choose your company',
              'Leads and knowledge stay separate in each workspace.',
            ),
            for (final slug in ['neoriz', 'emblingo'])
              Panel(
                child: InkWell(
                  onTap: () => api.selectCompany(slug),
                  child: Padding(
                    padding: const EdgeInsets.symmetric(vertical: 22),
                    child: Row(
                      children: [
                        CircleAvatar(
                          radius: 28,
                          backgroundColor: slug == 'neoriz'
                              ? teal
                              : const Color(0xff283b78),
                          child: Text(
                            slug == 'neoriz' ? 'N' : 'E',
                            style: const TextStyle(
                              fontSize: 30,
                              color: Colors.white,
                              fontWeight: FontWeight.bold,
                            ),
                          ),
                        ),
                        const SizedBox(width: 16),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                slug == 'neoriz'
                                    ? 'Neoriz Solutions'
                                    : 'Emblingo Technologies',
                                style: Theme.of(context).textTheme.titleLarge,
                              ),
                              const SizedBox(height: 6),
                              const Text('Open your sales workspace'),
                            ],
                          ),
                        ),
                        const Icon(Icons.arrow_forward),
                      ],
                    ),
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

class NativeShell extends StatefulWidget {
  const NativeShell({super.key});
  @override
  State<NativeShell> createState() => _ShellState();
}

class _ShellState extends State<NativeShell> {
  int index = 0;
  final scroll = ScrollController();
  @override
  void dispose() {
    scroll.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    final pages = [
      const DashboardScreen(),
      const FindLeadsScreen(),
      const PipelineScreen(),
      const FollowupsScreen(),
      const ReviewPage(embedded: true),
    ];
    return Scaffold(
      appBar: AppBar(
        title: Row(
          children: [
            ClipRRect(
              borderRadius: BorderRadius.circular(10),
              child: Image.asset('assets/logo.png', height: 34, width: 34),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Text(
                    'AIO LeadFlow',
                    style: TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
                  ),
                  Text(
                    api.companyName,
                    style: Theme.of(context).textTheme.labelSmall,
                  ),
                ],
              ),
            ),
          ],
        ),
        actions: [
          IconButton(
            tooltip: 'Settings',
            onPressed: () => launch(context, const SettingsScreen()),
            icon: const Icon(Icons.settings_outlined),
          ),
        ],
      ),
      body: SafeArea(
        child: Column(
          children: [
            if (api.offline)
              Container(
                width: double.infinity,
                color: Theme.of(context).colorScheme.tertiaryContainer,
                padding: const EdgeInsets.symmetric(
                  horizontal: 18,
                  vertical: 8,
                ),
                child: Row(
                  children: [
                    const Icon(Icons.cloud_off, size: 18),
                    const SizedBox(width: 8),
                    const Expanded(
                      child: Text(
                        'Connection interrupted • Pull down to retry',
                        style: TextStyle(fontSize: 12),
                      ),
                    ),
                  ],
                ),
              ),
            Expanded(
              child: RefreshIndicator(
                onRefresh: () async {
                  api.change();
                },
                child: ListView(
                  key: ValueKey(index),
                  controller: scroll,
                  padding: const EdgeInsets.fromLTRB(18, 16, 18, 32),
                  physics: const AlwaysScrollableScrollPhysics(),
                  children: [pages[index]],
                ),
              ),
            ),
          ],
        ),
      ),
      bottomNavigationBar: NavigationBar(
        selectedIndex: index,
        onDestinationSelected: (v) => setState(() => index = v),
        destinations: const [
          NavigationDestination(
            icon: Icon(Icons.space_dashboard_outlined),
            selectedIcon: Icon(Icons.space_dashboard),
            label: 'Dashboard',
          ),
          NavigationDestination(
            icon: Icon(Icons.search_outlined),
            selectedIcon: Icon(Icons.search),
            label: 'Find Leads',
          ),
          NavigationDestination(
            icon: Icon(Icons.view_kanban_outlined),
            selectedIcon: Icon(Icons.view_kanban),
            label: 'Clients',
          ),
          NavigationDestination(
            icon: Icon(Icons.event_outlined),
            selectedIcon: Icon(Icons.event),
            label: 'Follow-ups',
          ),
          NavigationDestination(
            icon: Icon(Icons.fact_check_outlined),
            selectedIcon: Icon(Icons.fact_check),
            label: 'Review',
          ),
        ],
      ),
    );
  }
}
