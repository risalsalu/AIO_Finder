import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:latlong2/latlong.dart';
import 'package:geolocator/geolocator.dart';
import 'core.dart';
import 'ui.dart';
import 'crm.dart';
import 'files.dart';

class DiscoveryScreen extends StatefulWidget {
  const DiscoveryScreen({
    super.key,
    this.mode = 'find',
    this.initialCategory,
    this.initialLatitude,
    this.initialLongitude,
    this.initialRadius,
  });
  final String mode;
  final String? initialCategory;
  final double? initialLatitude, initialLongitude, initialRadius;
  @override
  State<DiscoveryScreen> createState() => _DiscoveryState();
}

class _DiscoveryState extends State<DiscoveryScreen> {
  String mapSearch = '';
  double minRating = 0, maxDistance = 50;
  bool openNow = false, hasWebsite = false, hasPhone = false;
  final place = TextEditingController(),
      category = TextEditingController(text: 'restaurant'),
      search = TextEditingController();
  double lat = 9.9406, lng = 76.2653, radius = 3;
  String service = 'Any', runId = '';
  int score = 30, page = 1;
  bool contact = true, newOnly = false, force = false, showMap = false;
  Obj? result;
  List<Obj> locations = [];
  final selected = <String>{};
  final imported = <String>{};
  String? importingError;
  final map = MapController();
  bool get daily => widget.mode == 'daily';
  bool get library => widget.mode == 'library';
  bool get raw => widget.mode == 'map';
  @override
  void initState() {
    super.initState();
    showMap = widget.mode == 'map';
    category.text = widget.initialCategory ?? category.text;
    lat = widget.initialLatitude ?? lat;
    lng = widget.initialLongitude ?? lng;
    radius = widget.initialRadius ?? radius;
  }

  @override
  void dispose() {
    place.dispose();
    category.dispose();
    search.dispose();
    map.dispose();
    super.dispose();
  }

  void move(double a, double b) {
    setState(() {
      lat = a;
      lng = b;
    });
    try {
      map.move(LatLng(lat, lng), 13);
    } catch (_) {}
  }

  Future<void> useLocation() async {
    if (!await Geolocator.isLocationServiceEnabled()) {
      throw ApiFailure(
        'Turn on your phone’s location service or search for a place manually.',
      );
    }
    var permission = await Geolocator.checkPermission();
    if (permission == LocationPermission.denied) {
      permission = await Geolocator.requestPermission();
    }
    if (permission == LocationPermission.denied ||
        permission == LocationPermission.deniedForever) {
      throw ApiFailure(
        'Location permission was not granted. You can still enter a city manually.',
      );
    }
    final p = await Geolocator.getCurrentPosition(
      locationSettings: const LocationSettings(
        accuracy: LocationAccuracy.high,
        timeLimit: Duration(seconds: 20),
      ),
    );
    if (!mounted) return;
    move(p.latitude, p.longitude);
    final response = obj(
      await AppScope.of(context).call(
        '/api/location/reverse-geocode',
        query: {'lat': p.latitude, 'lng': p.longitude, 'accuracy': p.accuracy},
      ),
    );
    if (mounted) {
      setState(
        () => place.text = text(
          response['displayName'] ?? response['city'],
          'Current location',
        ),
      );
    }
  }

  Future<void> searchBusinesses() async {
    final api = AppScope.of(context);
    final q = {
      'category': category.text.trim(),
      'latitude': lat,
      'longitude': lng,
      'radius': radius,
      'refresh': force,
      if (!raw) 'service': service,
      if (!raw) 'minScore': score,
      if (!raw) 'contactableOnly': contact,
    };
    if (category.text.trim().isEmpty) {
      throw ApiFailure('Enter a business type first.');
    }
    final response = await api.call(
      raw ? '/api/search/nearby' : '/api/search/ranked',
      query: q,
      cache: false,
    );
    if (mounted) {
      setState(() {
        result = raw
            ? {
                'items': rows(response).map((b) => {'business': b}).toList(),
                'total': rows(response).length,
              }
            : obj(response);
        selected.clear();
        imported.clear();
      });
    }
  }

  Future<void> importSelected(Obj current) async {
    final api = AppScope.of(context);
    if (selected.isEmpty) return;
    Obj response;
    if (raw) {
      int count = 0;
      for (final id in selected.toList()) {
        if (imported.contains(id)) continue;
        await api.call('/api/lead', method: 'POST', data: {'businessId': id});
        imported.add(id);
        selected.remove(id);
        if (mounted) setState(() {});
        count++;
      }
      response = {'message': 'Added $count leads to your CRM.'};
    } else {
      response = obj(
        await api.call(
          daily ? '/api/scheduled-leads/import' : '/api/search/import',
          method: 'POST',
          data: {
            'businessIds': selected.toList(),
            'service': service,
            'minimumScore': score,
            if (!daily) 'runId': current['runId'],
          },
        ),
      );
      imported.addAll(
        rows(response['imported']).map((r) => text(r['businessId'])),
      );
    }
    if (mounted) {
      setState(() => selected.clear());
      toast(
        context,
        text(
          response['message'],
          'Imported ${rows(response['imported']).length}; skipped ${rows(response['skipped']).length}. ${rows(response['skipped']).map((s) => text(s['reason'])).join(' ')}',
        ),
      );
    }
  }

  Future<void> settings(Obj config) async {
    final api = AppScope.of(context);
    await editForm(
      context,
      'Daily discovery settings',
      [
        F(
          'enabled',
          'Scheduler',
          value: config['enabled'] == false ? 'Paused' : 'Enabled',
          options: ['Enabled', 'Paused'],
        ),
        F(
          'region',
          'Region',
          value: text(config['region'], 'Kerala'),
          options: ['Kerala', 'India'],
        ),
        F(
          'minScore',
          'Minimum score',
          numeric: true,
          value: text(config['minScore'], '30'),
        ),
        F(
          'categories',
          'Business types (comma separated)',
          value: (config['categories'] as List? ?? []).join(', '),
          required: true,
          lines: 3,
        ),
      ],
      heading: const Note(
        'Runs at 9:00 AM IST. Up to 20 contactable website opportunities; the server applies qualification rules.',
      ),
      save: (v) async {
        await api.call(
          '/api/scheduled-leads/config',
          method: 'PUT',
          data: {
            'enabled': v['enabled'] == 'Enabled',
            'region': v['region'],
            'hour': 9,
            'minute': 0,
            'service': 'Any',
            'minScore': int.tryParse(text(v['minScore'])) ?? 30,
            'contactableOnly': true,
            'categories': text(v['categories'])
                .split(',')
                .map((s) => s.trim())
                .where((s) => s.isNotEmpty)
                .toList(),
          },
        );
      },
    );
  }

  Future<void> export(Obj current, bool json) async {
    final data = rows(current['items']);
    final api = AppScope.of(context);
    String cell(dynamic v) {
      var s = text(v);
      if (RegExp(r'^[\s]*[=+@-]').hasMatch(s)) s = "'$s";
      return '"${s.replaceAll('"', '""')}"';
    }

    final csv = [
      [
        'Business',
        'Category',
        'City',
        'Phone',
        'Email',
        'Website',
        'Service',
        'Score',
        'Evidence',
        'Source',
      ],
      ...data.map((r) {
        final b = obj(r['business']), o = obj(r['recommended']);
        return [
          b['name'],
          b['category'],
          b['city'],
          b['phone'],
          b['email'],
          b['website'],
          o['service'],
          isPotentialOpportunity(o) ? potentialOpportunityLabel : o['score'],
          (o['evidence'] as List? ?? []).join(' • '),
          obj(r['source'])['url'],
        ];
      }),
    ].map((line) => line.map(cell).join(',')).join('\r\n');
    await api.saveBytes(
      'aio-discovery.${json ? 'json' : 'csv'}',
      json ? 'application/json' : 'text/csv',
      utf8.encode(json ? jsonEncode(data) : csv),
    );
  }

  @override
  Widget build(BuildContext context) {
    final api = AppScope.of(context);
    final title = daily
        ? 'Your daily opportunities'
        : library
        ? 'Saved businesses'
        : raw
        ? 'Explore the map'
        : 'Find your next client';
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        PageTitle(
          title,
          daily
              ? 'Up to 20 qualified website opportunities, selected at 9 AM IST.'
              : library
              ? 'Search the saved provider catalogue.'
              : 'Search a place and business type, then review the evidence.',
        ),
        if (!daily && !library)
          Panel(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                TextField(
                  controller: place,
                  decoration: const InputDecoration(
                    labelText: 'City, area or address',
                    prefixIcon: Icon(Icons.location_on_outlined),
                  ),
                ),
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: ActionButton(
                        'Find place',
                        () async {
                          final values = rows(
                            await api.call(
                              '/api/location/search',
                              query: {'query': place.text.trim()},
                              cache: false,
                            ),
                          );
                          if (mounted) setState(() => locations = values);
                        },
                        icon: Icons.search,
                        tonal: true,
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: ActionButton(
                        'Use GPS',
                        useLocation,
                        icon: Icons.my_location,
                        tonal: true,
                      ),
                    ),
                  ],
                ),
                ...locations
                    .take(5)
                    .map(
                      (l) => ListTile(
                        contentPadding: EdgeInsets.zero,
                        title: Text(text(l['displayName'])),
                        onTap: () {
                          move(
                            (l['latitude'] as num).toDouble(),
                            (l['longitude'] as num).toDouble(),
                          );
                          setState(() {
                            place.text = text(l['displayName']);
                            locations = [];
                          });
                        },
                      ),
                    ),
                const SizedBox(height: 12),
                TextField(
                  controller: category,
                  decoration: const InputDecoration(
                    labelText: 'Business type',
                    hintText: 'Clinic, salon, restaurant…',
                    prefixIcon: Icon(Icons.storefront_outlined),
                  ),
                ),
                const SizedBox(height: 10),
                Text('Search radius: ${radius.toStringAsFixed(0)} km'),
                Slider(
                  value: radius,
                  min: 1,
                  max: 30,
                  divisions: 29,
                  label: '${radius.round()} km',
                  onChanged: (v) => setState(() => radius = v),
                ),
                SwitchListTile(
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Refresh provider data'),
                  value: force,
                  onChanged: (v) => setState(() => force = v),
                ),
                ActionButton(
                  'Search businesses',
                  searchBusinesses,
                  icon: Icons.travel_explore,
                ),
                const SizedBox(height: 8),
                TextButton.icon(
                  onPressed: () => editForm(
                    context,
                    'Understand a search',
                    [
                      F(
                        'query',
                        'Describe the businesses you want',
                        lines: 3,
                        required: true,
                        min: 3,
                      ),
                    ],
                    submit: 'Interpret',
                    save: (v) async {
                      final parsed = obj(
                        await api.call(
                          '/api/assistant/parse-search',
                          method: 'POST',
                          data: v,
                        ),
                      );
                      if (mounted) {
                        setState(() {
                          category.text = text(
                            parsed['category'],
                            category.text,
                          );
                          place.text = text(
                            parsed['locationQuery'],
                            place.text,
                          );
                          service = services.contains(parsed['service'])
                              ? text(parsed['service'])
                              : service;
                          contact = parsed['contactableOnly'] == true;
                        });
                      }
                    },
                  ),
                  icon: const Icon(Icons.auto_awesome),
                  label: const Text('Describe your search'),
                ),
                TextButton.icon(
                  onPressed: () => editForm(
                    context,
                    'Map centre',
                    [
                      F(
                        'latitude',
                        'Latitude',
                        value: '$lat',
                        numeric: true,
                        required: true,
                      ),
                      F(
                        'longitude',
                        'Longitude',
                        value: '$lng',
                        numeric: true,
                        required: true,
                      ),
                    ],
                    submit: 'Use coordinates',
                    save: (v) async {
                      final a = double.parse(v['latitude']),
                          b = double.parse(v['longitude']);
                      if (a < -90 || a > 90 || b < -180 || b > 180) {
                        throw ApiFailure('Enter valid map coordinates.');
                      }
                      move(a, b);
                    },
                  ),
                  icon: const Icon(Icons.pin_drop_outlined),
                  label: Text(
                    '${lat.toStringAsFixed(4)}, ${lng.toStringAsFixed(4)}',
                  ),
                ),
              ],
            ),
          ),
        if (!raw)
          Panel(
            child: Column(
              children: [
                Row(
                  children: [
                    Expanded(
                      child: DropdownButtonFormField<String>(
                        initialValue: service,
                        decoration: const InputDecoration(labelText: 'Service'),
                        isExpanded: true,
                        items: services
                            .map(
                              (s) => DropdownMenuItem(
                                value: s,
                                child: Text(
                                  label(s),
                                  overflow: TextOverflow.ellipsis,
                                ),
                              ),
                            )
                            .toList(),
                        onChanged: (v) => setState(() {
                          service = v ?? 'Any';
                          page = 1;
                          selected.clear();
                        }),
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: DropdownButtonFormField<int>(
                        initialValue: score,
                        decoration: const InputDecoration(
                          labelText: 'Min. score',
                        ),
                        items: [0, 20, 30, 40, 60, 80]
                            .map(
                              (v) => DropdownMenuItem(
                                value: v,
                                child: Text('$v+'),
                              ),
                            )
                            .toList(),
                        onChanged: (v) => setState(() {
                          score = v ?? 0;
                          page = 1;
                          selected.clear();
                        }),
                      ),
                    ),
                  ],
                ),
                if (!daily)
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Phone or email available'),
                    value: contact,
                    onChanged: (v) => setState(() => contact = v),
                  ),
                if (daily || library) ...[
                  const SizedBox(height: 12),
                  TextField(
                    controller: search,
                    onSubmitted: (_) => setState(() {
                      page = 1;
                      selected.clear();
                    }),
                    decoration: InputDecoration(
                      hintText: 'Search businesses, city or category',
                      prefixIcon: const Icon(Icons.search),
                      suffixIcon: IconButton(
                        tooltip: 'Apply search',
                        onPressed: () => setState(() {
                          page = 1;
                          selected.clear();
                        }),
                        icon: const Icon(Icons.arrow_forward),
                      ),
                    ),
                  ),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Not yet in my CRM'),
                    value: newOnly,
                    onChanged: (v) => setState(() => newOnly = v),
                  ),
                ],
              ],
            ),
          ),
        if (daily || library)
          ApiView(
            path: daily ? '/api/scheduled-leads' : '/api/search/library',
            query: {
              'page': page,
              'pageSize': 20,
              'service': service,
              'minScore': score,
              'contactableOnly': true,
              'newOnly': newOnly,
              'search': search.text.trim(),
              if (runId.isNotEmpty) 'runId': runId,
            },
            builder: (d, refresh) => results(obj(d)),
          ),
        if (!daily && !library && result == null)
          const Empty(
            'Choose an area to begin',
            'You control where discovery searches. Map and provider availability depend on your connection.',
          ),
        if (!daily && !library && result != null) results(result!),
      ],
    );
  }

  Widget results(Obj current) {
    final api = AppScope.of(context);
    final data = rows(current['items']);
    final visible = raw
        ? data.where((r) {
            final b = obj(r['business']);
            return '${b['name']} ${b['address']} ${b['category']}'
                    .toLowerCase()
                    .contains(mapSearch.toLowerCase()) &&
                (b['rating'] as num? ?? 0) >= minRating &&
                (!hasPhone || text(b['phone']).isNotEmpty) &&
                (!hasWebsite || text(b['website']).isNotEmpty) &&
                (!openNow ||
                    b['isOpenNow'] == true ||
                    text(b['openingHours']).toLowerCase() == 'open now') &&
                (b['distance'] as num? ?? 0) <= maxDistance;
          }).toList()
        : data
              .where(
                (r) => (obj(r['recommended'])['score'] as num? ?? 0) >= score,
              )
              .toList();
    final config = obj(current['config']);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (raw) ...[
          TextField(
            onChanged: (v) => setState(() => mapSearch = v),
            decoration: const InputDecoration(
              labelText: 'Filter results by name or address',
              prefixIcon: Icon(Icons.search),
            ),
          ),
          TextButton.icon(
            onPressed: () => editForm(
              context,
              'Map result filters',
              [
                F(
                  'rating',
                  'Minimum rating',
                  value: '$minRating',
                  numeric: true,
                ),
                F(
                  'distance',
                  'Maximum distance (km)',
                  value: '$maxDistance',
                  numeric: true,
                ),
                F(
                  'website',
                  'Website listed',
                  value: hasWebsite ? 'Yes' : 'Any',
                  options: ['Any', 'Yes'],
                ),
                F(
                  'phone',
                  'Phone available',
                  value: hasPhone ? 'Yes' : 'Any',
                  options: ['Any', 'Yes'],
                ),
                F(
                  'open',
                  'Open now',
                  value: openNow ? 'Yes' : 'Any',
                  options: ['Any', 'Yes'],
                ),
              ],
              save: (v) async {
                final rating = double.tryParse(v['rating']) ?? 0,
                    distance = double.tryParse(v['distance']) ?? 50;
                if (rating < 0 || rating > 5 || distance <= 0) {
                  throw ApiFailure(
                    'Use a rating from 0 to 5 and a positive distance.',
                  );
                }
                setState(() {
                  minRating = rating;
                  maxDistance = distance;
                  hasWebsite = v['website'] == 'Yes';
                  hasPhone = v['phone'] == 'Yes';
                  openNow = v['open'] == 'Yes';
                });
              },
            ),
            icon: const Icon(Icons.tune),
            label: const Text('Rating, contact and opening filters'),
          ),
          if (openNow)
            const Note(
              'Only businesses with an explicit open-now signal are shown. Missing opening information is not treated as open.',
            ),
        ],
        if (daily)
          Panel(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Row(
                  children: [
                    const Icon(Icons.schedule, color: teal),
                    const SizedBox(width: 8),
                    Expanded(
                      child: Text(
                        config['enabled'] == false
                            ? 'Daily scan paused'
                            : 'Daily scan • 9:00 AM IST',
                        style: const TextStyle(fontWeight: FontWeight.bold),
                      ),
                    ),
                    if (api.admin)
                      IconButton(
                        tooltip: 'Scheduler settings',
                        onPressed: () => settings(config),
                        icon: const Icon(Icons.tune),
                      ),
                  ],
                ),
                Text('Next run: ${date(current['nextRunUtc'])}'),
                Text(
                  'Latest run: ${text(obj(current['latestRun'])['status'], 'No run yet')}',
                ),
                if (api.admin)
                  ActionButton(
                    'Run discovery now',
                    () async {
                      if (!await confirm(
                        context,
                        'Start a discovery scan?',
                        'The server will scan the configured region and keep up to 20 qualified leads.',
                      )) {
                        return;
                      }
                      await api.call(
                        '/api/scheduled-leads/run',
                        method: 'POST',
                        data: {},
                      );
                      if (mounted) {
                        toast(
                          context,
                          'Discovery queued. Check back after the scan finishes.',
                        );
                      }
                    },
                    tonal: true,
                    icon: Icons.play_arrow,
                  ),
                if (rows(current['recentRuns']).isNotEmpty)
                  ExpansionTile(
                    title: const Text('Recent runs'),
                    children: [
                      ListTile(
                        title: const Text('Latest daily results'),
                        onTap: () => setState(() => runId = ''),
                      ),
                      ...rows(current['recentRuns']).map(
                        (r) => ListTile(
                          title: Text('${r['region']} • ${r['status']}'),
                          subtitle: Text(
                            '${date(r['startedAt'])} • ${r['potentialLeadsCaptured']} leads',
                          ),
                          onTap: () => setState(() => runId = text(r['runId'])),
                        ),
                      ),
                    ],
                  ),
              ],
            ),
          ),
        if (text(current['notice']).isNotEmpty) Note(text(current['notice'])),
        Row(
          children: [
            Expanded(
              child: Text(
                '${current['total'] ?? visible.length} potential businesses',
                style: Theme.of(context).textTheme.titleMedium,
              ),
            ),
            IconButton(
              tooltip: showMap ? 'Hide map' : 'Show map',
              onPressed: () => setState(() => showMap = !showMap),
              icon: Icon(showMap ? Icons.list : Icons.map_outlined),
            ),
            PopupMenuButton<String>(
              tooltip: 'Export results',
              onSelected: (v) async {
                try {
                  if (v == 'pdf') {
                    await saveDocument(
                      api,
                      '${api.companyName} • Discovered businesses',
                      visible
                          .map((r) {
                            final b = obj(r['business']);
                            return '${b['name']}\n${text(b['category'])} • ${text(b['city'] ?? b['address'])}\nPhone: ${text(b['phone'], 'Not listed')}\nEmail: ${text(b['email'], 'Not listed')}\nWebsite: ${text(b['website'], 'Not listed')}';
                          })
                          .join('\n\n'),
                      'aio-discovery',
                      'pdf',
                    );
                  } else {
                    await export({'items': visible}, v == 'json');
                  }
                } catch (e) {
                  if (mounted) toast(context, e.toString());
                }
              },
              itemBuilder: (_) => const [
                PopupMenuItem(value: 'csv', child: Text('Save CSV')),
                PopupMenuItem(value: 'json', child: Text('Save JSON')),
                PopupMenuItem(value: 'pdf', child: Text('Save PDF')),
              ],
            ),
          ],
        ),
        if (showMap)
          Container(
            height: 310,
            margin: const EdgeInsets.symmetric(vertical: 14),
            clipBehavior: Clip.antiAlias,
            decoration: BoxDecoration(borderRadius: BorderRadius.circular(20)),
            child: FlutterMap(
              mapController: map,
              options: MapOptions(
                initialCenter: LatLng(lat, lng),
                initialZoom: 12,
                onTap: (_, p) => move(p.latitude, p.longitude),
              ),
              children: [
                TileLayer(
                  urlTemplate: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png',
                  userAgentPackageName: 'com.neorizsolutions.aio_finder',
                ),
                CircleLayer(
                  circles: [
                    CircleMarker(
                      point: LatLng(lat, lng),
                      radius: radius * 1000,
                      useRadiusInMeter: true,
                      color: teal.withValues(alpha: .08),
                      borderColor: teal,
                      borderStrokeWidth: 1,
                    ),
                  ],
                ),
                MarkerLayer(
                  markers: [
                    Marker(
                      point: LatLng(lat, lng),
                      child: const Icon(Icons.my_location, color: teal),
                    ),
                    ...visible
                        .where(
                          (r) =>
                              obj(r['business'])['latitude'] is num &&
                              obj(r['business'])['longitude'] is num,
                        )
                        .map((r) {
                          final b = obj(r['business']);
                          return Marker(
                            point: LatLng(
                              (b['latitude'] as num).toDouble(),
                              (b['longitude'] as num).toDouble(),
                            ),
                            width: 44,
                            height: 44,
                            child: IconButton(
                              tooltip: text(b['name']),
                              onPressed: () => businessDetails(r),
                              icon: const Icon(
                                Icons.location_on,
                                color: teal,
                                size: 32,
                              ),
                            ),
                          );
                        }),
                  ],
                ),
                Align(
                  alignment: Alignment.bottomRight,
                  child: Material(
                    color: Colors.white,
                    child: TextButton(
                      onPressed: () =>
                          api.open('https://www.openstreetmap.org/copyright'),
                      child: const Text(
                        '© OpenStreetMap contributors',
                        style: TextStyle(fontSize: 10, color: teal),
                      ),
                    ),
                  ),
                ),
              ],
            ),
          ),
        if (visible.isNotEmpty) ...[
          Row(
            children: [
              TextButton(
                onPressed: () => setState(() {
                  selected.clear();
                  selected.addAll(
                    visible
                        .where(
                          (r) =>
                              r['existingLeadId'] == null &&
                              !imported.contains(
                                text(obj(r['business'])['id']),
                              ),
                        )
                        .take(20)
                        .map((r) => text(obj(r['business'])['id'])),
                  );
                }),
                child: const Text('Select top 20'),
              ),
              const Spacer(),
              TextButton(
                onPressed: () => setState(() => selected.clear()),
                child: const Text('Clear'),
              ),
            ],
          ),
          ActionButton(
            'Add selected to CRM (${selected.length})',
            () => importSelected(current),
            enabled: selected.isNotEmpty,
            icon: Icons.add_circle_outline,
          ),
          const SizedBox(height: 14),
        ],
        if (visible.isEmpty)
          const Empty(
            'No matching leads yet',
            'Try different filters or check back after the next scan. Daily results can contain fewer than 20 when qualification requirements are not met.',
          ),
        ...visible.map((r) {
          final b = obj(r['business']), o = obj(r['recommended']);
          final id = text(b['id']);
          final added = r['existingLeadId'] != null || imported.contains(id);
          return Panel(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Row(
                  children: [
                    Checkbox(
                      value: selected.contains(id),
                      onChanged: added
                          ? null
                          : (v) => setState(() {
                              if (v == true && selected.length < 20) {
                                selected.add(id);
                              } else {
                                selected.remove(id);
                              }
                            }),
                    ),
                    Expanded(
                      child: Text(
                        text(b['name']),
                        style: Theme.of(context).textTheme.titleMedium
                            ?.copyWith(fontWeight: FontWeight.w800),
                      ),
                    ),
                    if (o['score'] != null && !isPotentialOpportunity(o))
                      ChipLabel('${o['score']} pts'),
                  ],
                ),
                Text(
                  [
                    b['category'],
                    b['city'],
                  ].where((v) => text(v).isNotEmpty).join(' • '),
                ),
                const SizedBox(height: 10),
                Text(
                  text(b['phone'] ?? b['email'], 'No phone or email recorded'),
                ),
                if (isPotentialOpportunity(o))
                  const Padding(
                    padding: EdgeInsets.only(top: 10),
                    child: Text(
                      potentialOpportunityLabel,
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                  ),
                QuickCallButton(b['phone']),
                if (o.isNotEmpty) ...[
                  const SizedBox(height: 10),
                  Text(
                    label(text(o['service'])),
                    style: const TextStyle(fontWeight: FontWeight.w700),
                  ),
                  ...List.from(o['evidence'] ?? []).map((e) => Text('• $e')),
                ],
                const SizedBox(height: 12),
                Row(
                  children: [
                    Expanded(
                      child: OutlinedButton(
                        onPressed: () => businessDetails(r),
                        child: const Text('View details'),
                      ),
                    ),
                    if (added) ...[
                      const SizedBox(width: 10),
                      const ChipLabel('In CRM'),
                    ],
                  ],
                ),
              ],
            ),
          );
        }),
        if (library)
          Row(
            mainAxisAlignment: MainAxisAlignment.spaceBetween,
            children: [
              TextButton(
                onPressed: page > 1 ? () => setState(() => page--) : null,
                child: const Text('Previous'),
              ),
              Text('Page $page'),
              TextButton(
                onPressed: page * 20 < (current['total'] as num? ?? 0)
                    ? () => setState(() => page++)
                    : null,
                child: const Text('Next'),
              ),
            ],
          ),
        const Note(
          'Provider records show potential fit, not confirmed buying intent or a verified opening date.',
        ),
      ],
    );
  }

  void businessDetails(Obj r) {
    final b = obj(r['business']);
    final api = AppScope.of(context);
    launch(
      context,
      DetailPage(
        text(b['name']),
        Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Panel(child: InfoBlocks(b)),
            if (obj(r['recommended']).isNotEmpty)
              Panel(
                child: InfoBlocks(presentedOpportunity(obj(r['recommended']))),
              ),
            if (text(obj(r['source'])['url']).isNotEmpty)
              ActionButton(
                'Open provider source',
                () => api.open(text(obj(r['source'])['url'])),
                tonal: true,
                icon: Icons.open_in_new,
              ),
            if (r['existingLeadId'] != null)
              ActionButton('Open CRM record', () async {
                await launch(context, LeadDetail(text(r['existingLeadId'])));
              }, icon: Icons.view_kanban_outlined),
          ],
        ),
      ),
    );
  }
}
