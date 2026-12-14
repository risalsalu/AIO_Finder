import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Radar, Clock, Play, Settings2, ArrowDownToLine, CheckCircle2,
  ExternalLink, MapPin, Sparkles, RefreshCw,
} from 'lucide-react';
import api from '../lib/axios';
import { isPotentialOpportunity, potentialOpportunityLabel } from '../lib/opportunity';
import { useAuth } from '../context/AuthContext';
import { safeHttpUrl } from '../lib/html';
import { apiError, discoveryCsv, serviceLabels, type RankedListing } from '../lib/discovery';
import DailyVerification, { QualificationChecks, type Qualification } from '../components/crm/DailyVerification';

interface ScheduledDiscoveryConfig {
  enabled: boolean;
  region: 'Kerala' | 'India';
  hour: number;
  minute: number;
  timeZoneId: string;
  service: string;
  minScore: number;
  contactableOnly: boolean;
  categories: string[];
  updatedAt?: string;
}

interface ScheduledDiscoveryRunSummary {
  runId: string;
  region: string;
  trigger: string;
  status: string;
  startedAt: string;
  completedAt: string;
  hubsTotal: number;
  hubsSucceeded: number;
  hubsFailed: number;
  totalBusinessesScanned: number;
  potentialLeadsCaptured: number;
  errorSummary?: string;
}

interface ScheduledLeadItem extends RankedListing {
  qualification?: Qualification;
  scheduleMeta?: {
    businessId: string;
    region: string;
    hubName: string;
    state: string;
    matchedCategory: string;
    recommendedService: string;
    recommendedScore: number;
    confidence: string;
    hasContact: boolean;
    discoveredAt: string;
  };
}

interface ScheduledLeadsResponse {
  total: number;
  page: number;
  pageSize: number;
  config: ScheduledDiscoveryConfig;
  nextRunUtc?: string;
  latestRun?: ScheduledDiscoveryRunSummary;
  recentRuns: ScheduledDiscoveryRunSummary[];
  hubCounts: { kerala: number; india: number };
  items: ScheduledLeadItem[];
}

const field = 'min-w-0 w-full rounded-xl border border-border bg-background px-3 py-2.5 text-sm';
const button = 'rounded-xl bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground disabled:opacity-50';

function formatTime12(hour: number, minute: number): string {
  const period = hour >= 12 ? 'PM' : 'AM';
  const h12 = hour % 12 === 0 ? 12 : hour % 12;
  return `${h12}:${String(minute).padStart(2, '0')} ${period} IST`;
}

export default function ScheduledLeads() {
  const { user } = useAuth();
  const isAdmin = user?.role === 'Admin';
  const client = useQueryClient();

  const [regionFilter, setRegionFilter] = useState('All');
  const [serviceFilter, setServiceFilter] = useState('Any');
  const [minScore, setMinScore] = useState(30);
  const [contactableOnly, setContactableOnly] = useState(true);
  const [newOnly, setNewOnly] = useState(false);
  const [search, setSearch] = useState('');
  const [runId, setRunId] = useState('');
  const [page, setPage] = useState(1);

  const [selected, setSelected] = useState<string[]>([]);
  const [importedIds, setImportedIds] = useState<string[]>([]);
  const [showSettings, setShowSettings] = useState(false);
  const [configDraft, setConfigDraft] = useState<ScheduledDiscoveryConfig | null>(null);

  const queryParams = {
    region: regionFilter === 'All' ? undefined : regionFilter,
    service: serviceFilter,
    minScore,
    contactableOnly,
    newOnly,
    search: search.trim() || undefined,
    runId: runId || undefined,
    page,
    pageSize: 20,
  };

  const query = useQuery<ScheduledLeadsResponse>({
    queryKey: ['scheduled-leads', queryParams],
    queryFn: async () => (await api.get('/api/scheduled-leads', { params: queryParams })).data,
  });

  const saveConfig = useMutation({
    mutationFn: async (draft: ScheduledDiscoveryConfig) =>
      (await api.put('/api/scheduled-leads/config', {
        enabled: draft.enabled,
        region: draft.region,
        hour: draft.hour,
        minute: draft.minute,
        service: draft.service,
        minScore: draft.minScore,
        contactableOnly: draft.contactableOnly,
        categories: draft.categories,
      })).data,
    onSuccess: (res) => {
      setConfigDraft(res.config);
      client.invalidateQueries({ queryKey: ['scheduled-leads'] });
    },
  });

  const triggerRun = useMutation<{ jobId: string; region: string; message: string }, unknown, string | undefined>({
    mutationFn: async (region?: string) =>
      (await api.post('/api/scheduled-leads/run', region ? { region } : {})).data,
    onSuccess: () => {
      setTimeout(() => client.invalidateQueries({ queryKey: ['scheduled-leads'] }), 3000);
    },
  });

  const imports = useMutation<{
    imported: { businessId: string; leadId: string }[];
    skipped: { businessId: string; reason: string }[];
    auditsQueued: number;
  }>({
    mutationFn: async () =>
      (await api.post('/api/scheduled-leads/import', {
        businessIds: selected,
        service: serviceFilter,
        minimumScore: minScore,
      })).data,
    onSuccess: (response) => {
      setImportedIds(ids => [...new Set([...ids, ...response.imported.map(r => r.businessId)])]);
      setSelected([]);
      for (const key of ['scheduled-leads', 'leads', 'prospects', 'dashboard-summary', 'workspace']) {
        client.invalidateQueries({ queryKey: [key] });
      }
    },
  });

  const data = query.data;
  const config = data?.config;
  const rows = data?.items ?? [];
  const available = rows.filter(r => !r.existingLeadId && !importedIds.includes(r.business.id));
  const totalPages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;

  const exportRows = () => {
    const blob = new Blob(['\ufeff' + discoveryCsv(rows)], { type: 'text/csv;charset=utf-8' });
    const href = URL.createObjectURL(blob);
    const anchor = document.createElement('a');
    anchor.href = href;
    anchor.download = `aio-daily-potential-leads-${regionFilter.toLowerCase()}.csv`;
    anchor.click();
    setTimeout(() => URL.revokeObjectURL(href), 1000);
  };

  return (
    <div className="min-w-0 space-y-6 pb-8 [overflow-wrap:anywhere]">
      <section className="rounded-2xl border border-primary/20 bg-gradient-to-br from-primary/15 via-card to-card p-6">
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div className="space-y-2">
            <div className="flex items-center gap-2 text-sm font-semibold text-primary">
              <Radar size={18} /> DAILY POTENTIAL LEADS SCHEDULER
            </div>
            <h2 className="text-3xl font-bold">Automated Kerala &amp; All-India Lead Discovery</h2>
            <p className="max-w-3xl text-muted-foreground">
              Selects up to 20 contactable website opportunities every day at {config ? formatTime12(config.hour, config.minute) : '9:00 AM IST'} across{' '}
              {config?.region === 'India'
                ? `${data?.hubCounts.india ?? 30} major India hubs`
                : `${data?.hubCounts.kerala ?? 14} Kerala district hubs`}
              . Each shortlisted business passes identity, website discovery, contact and website-need checks. Buying interest still needs owner confirmation.
            </p>
          </div>
          <div className="flex flex-wrap gap-2">
            <button
              type="button"
              onClick={() => query.refetch()}
              className="flex items-center gap-2 rounded-xl border border-border bg-card px-3.5 py-2.5 text-sm font-medium hover:bg-secondary"
            >
              <RefreshCw size={15} className={query.isFetching ? 'animate-spin' : ''} /> Refresh
            </button>
            {isAdmin && (
              <>
                <button
                  type="button"
                  onClick={() => {
                    if (config) setConfigDraft(config);
                    setShowSettings(s => !s);
                  }}
                  className="flex items-center gap-2 rounded-xl border border-border bg-card px-3.5 py-2.5 text-sm font-medium hover:bg-secondary"
                >
                  <Settings2 size={15} /> Schedule Settings
                </button>
                <button
                  type="button"
                  disabled={triggerRun.isPending}
                  onClick={() => triggerRun.mutate(config?.region)}
                  className={button + ' flex items-center gap-2'}
                >
                  <Play size={15} /> {triggerRun.isPending ? 'Queueing…' : `Run ${config?.region ?? 'Kerala'} Now`}
                </button>
              </>
            )}
          </div>
        </div>

        <div className="mt-5 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <div className="rounded-xl border border-border bg-background/70 p-4">
            <div className="flex items-center gap-2 text-xs font-medium text-muted-foreground">
              <Clock size={14} /> Schedule Status
            </div>
            <div className="mt-1.5 text-lg font-bold">
              {config?.enabled ? (
                <span className="text-emerald-600 dark:text-emerald-400">
                  Active · {formatTime12(config.hour, config.minute)}
                </span>
              ) : (
                <span className="text-amber-600 dark:text-amber-400">Paused</span>
              )}
            </div>
            <p className="mt-0.5 text-xs text-muted-foreground">
              {data?.nextRunUtc ? `Next: ${new Date(data.nextRunUtc).toLocaleString()}` : 'Enable to schedule daily runs'}
            </p>
          </div>

          <div className="rounded-xl border border-border bg-background/70 p-4">
            <div className="flex items-center gap-2 text-xs font-medium text-muted-foreground">
              <MapPin size={14} /> Coverage Region
            </div>
            <div className="mt-1.5 text-lg font-bold">{config?.region ?? 'Kerala'}</div>
            <p className="mt-0.5 text-xs text-muted-foreground">
              Min score {config?.minScore ?? 30}+ · {config?.contactableOnly ? 'Contactable only' : 'All potential fits'}
            </p>
          </div>

          <div className="rounded-xl border border-border bg-background/70 p-4">
            <div className="flex items-center gap-2 text-xs font-medium text-muted-foreground">
              <Sparkles size={14} /> Matching Potential Leads
            </div>
            <div className="mt-1.5 text-lg font-bold">{data?.total ?? '—'}</div>
            <p className="mt-0.5 text-xs text-muted-foreground">Filtered by your current view</p>
          </div>

          <div className="rounded-xl border border-border bg-background/70 p-4">
            <div className="flex items-center gap-2 text-xs font-medium text-muted-foreground">
              <Radar size={14} /> Last Scheduled Run
            </div>
            <div className="mt-1.5 text-lg font-bold">
              {data?.latestRun
                ? `${data.latestRun.potentialLeadsCaptured} leads (${data.latestRun.region})`
                : 'No runs yet'}
            </div>
            <p className="mt-0.5 text-xs text-muted-foreground">
              {data?.latestRun
                ? `${data.latestRun.status} · ${new Date(data.latestRun.completedAt).toLocaleString()}`
                : isAdmin
                  ? 'Click Run Now to run your first scan'
                  : 'Waiting for first 12:00 IST run'}
            </p>
          </div>
        </div>
      </section>

      {triggerRun.isSuccess && (
        <div role="status" className="rounded-xl border border-emerald-500/30 bg-emerald-500/10 p-4 text-sm text-emerald-700 dark:text-emerald-300">
          <CheckCircle2 className="mr-2 inline" size={16} />
          {triggerRun.data.message} Results will appear here as hubs complete.
        </div>
      )}
      {triggerRun.isError && (
        <p role="alert" className="rounded-xl border border-red-500/30 bg-red-500/10 p-4 text-sm text-red-700 dark:text-red-300">
          {apiError(triggerRun.error)}
        </p>
      )}

      {isAdmin && showSettings && configDraft && (
        <form
          className="space-y-4 rounded-2xl border border-primary/30 bg-card p-5"
          onSubmit={e => {
            e.preventDefault();
            saveConfig.mutate(configDraft);
          }}
        >
          <div className="flex items-center justify-between">
            <h3 className="text-lg font-bold">Daily Scheduler Configuration (IST)</h3>
            <label className="flex items-center gap-2 text-sm font-medium">
              <input
                type="checkbox"
                checked={configDraft.enabled}
                onChange={e => setConfigDraft({ ...configDraft, enabled: e.target.checked })}
              />
              Scheduler Enabled
            </label>
          </div>

          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <label className="text-sm">
              Target Region
              <select
                className={field}
                value={configDraft.region}
                onChange={e => setConfigDraft({ ...configDraft, region: e.target.value as 'Kerala' | 'India' })}
              >
                <option value="Kerala">Kerala (All {data?.hubCounts.kerala ?? 14} Districts)</option>
                <option value="India">All India ({data?.hubCounts.india ?? 30} Major Hubs)</option>
              </select>
            </label>

            <label className="text-sm">
              Daily Run Time (IST)
              <select
                className={field}
                value={configDraft.hour}
                disabled
                onChange={e => setConfigDraft({ ...configDraft, hour: Number(e.target.value), minute: 0 })}
              >
                <option value={12}>12:00 PM (Noon IST)</option>
                <option value={0}>12:00 AM (Midnight IST)</option>
                {Array.from({ length: 24 }, (_, h) => h)
                  .filter(h => h !== 12 && h !== 0)
                  .map(h => (
                    <option key={h} value={h}>{formatTime12(h, 0)}</option>
                  ))}
              </select>
            </label>

            <label className="text-sm">
              Target Service
              <select
                className={field}
                value={configDraft.service}
                disabled
                onChange={e => setConfigDraft({ ...configDraft, service: e.target.value })}
              >
                {Object.entries(serviceLabels).map(([k, v]) => (
                  <option key={k} value={k}>{v}</option>
                ))}
              </select>
            </label>

            <label className="text-sm">
              Minimum Potential Score
              <select
                className={field}
                value={configDraft.minScore}
                onChange={e => setConfigDraft({ ...configDraft, minScore: Number(e.target.value) })}
              >
                {[20, 30, 40, 60, 80].map(s => (
                  <option key={s} value={s}>{s}+ / 100</option>
                ))}
              </select>
            </label>
          </div>

          <div className="flex flex-wrap items-center justify-between gap-3">
            <label className="flex items-center gap-2 text-sm">
              <input
                type="checkbox"
                checked={configDraft.contactableOnly}
                disabled
                onChange={e => setConfigDraft({ ...configDraft, contactableOnly: e.target.checked })}
              />
              Only capture leads with phone or email
            </label>
            <div className="flex items-center gap-3">
              {saveConfig.isSuccess && <span className="text-sm text-emerald-600 dark:text-emerald-400">Saved &amp; synced with Hangfire.</span>}
              {saveConfig.isError && <span className="text-sm text-red-600 dark:text-red-400">{apiError(saveConfig.error)}</span>}
              <button type="submit" disabled={saveConfig.isPending} className={button}>
                {saveConfig.isPending ? 'Saving…' : 'Save Schedule'}
              </button>
            </div>
          </div>
        </form>
      )}

      <DailyVerification admin={isAdmin} />

      <section aria-label="Potential leads filters" className="grid gap-4 rounded-2xl border border-border bg-card p-5 sm:grid-cols-2 xl:grid-cols-4">
        <label className="text-sm">
          Region
          <select
            className={field}
            value={regionFilter}
            onChange={e => { setRegionFilter(e.target.value); setPage(1); setSelected([]); }}
          >
            <option value="All">All Regions (Kerala &amp; India)</option>
            <option value="Kerala">Kerala</option>
            <option value="India">All India</option>
          </select>
        </label>

        <label className="text-sm">
          Service Opportunity
          <select
            className={field}
            value={serviceFilter}
            onChange={e => { setServiceFilter(e.target.value); setPage(1); setSelected([]); }}
          >
            {Object.entries(serviceLabels).map(([key, label]) => (
              <option key={key} value={key}>{label}</option>
            ))}
          </select>
        </label>

        <label className="text-sm">
          Minimum Potential Score
          <select
            className={field}
            value={minScore}
            onChange={e => { setMinScore(Number(e.target.value)); setPage(1); setSelected([]); }}
          >
            {[0, 30, 40, 60, 80].map(score => (
              <option key={score} value={score}>{score === 0 ? 'All scores' : `${score}+ / 100`}</option>
            ))}
          </select>
        </label>

        <label className="text-sm">
          Search City, Hub, or Business
          <input
            className={field}
            value={search}
            onChange={e => { setSearch(e.target.value); setPage(1); }}
            placeholder="e.g. Kochi, Mumbai, clinic..."
          />
        </label>

        <label className="text-sm">
          Discovery Run
          <select
            className={field}
            value={runId}
            onChange={e => { setRunId(e.target.value); setPage(1); setSelected([]); }}
          >
            <option value="">All Captured Runs</option>
            {(data?.recentRuns ?? []).map(r => (
              <option key={r.runId} value={r.runId}>
                {r.region} · {new Date(r.startedAt).toLocaleDateString()} ({r.potentialLeadsCaptured} leads)
              </option>
            ))}
          </select>
        </label>

        <label className="flex items-center gap-2 text-sm">
          <input
            type="checkbox"
            checked={contactableOnly}
            onChange={e => { setContactableOnly(e.target.checked); setPage(1); }}
          />
          Has phone or email
        </label>

        <label className="flex items-center gap-2 text-sm">
          <input
            type="checkbox"
            checked={newOnly}
            onChange={e => { setNewOnly(e.target.checked); setPage(1); }}
          />
          Not yet in CRM
        </label>
      </section>

      {query.isError && (
        <p role="alert" className="rounded-xl border border-red-500/30 bg-red-500/10 p-4 text-red-700 dark:text-red-300">
          {apiError(query.error)}
        </p>
      )}
      {imports.isError && (
        <p role="alert" className="rounded-xl border border-red-500/30 bg-red-500/10 p-4 text-red-700 dark:text-red-300">
          {apiError(imports.error)}
        </p>
      )}
      {imports.data && (
        <div role="status" className="rounded-xl border border-emerald-500/30 bg-emerald-500/10 p-4 text-sm">
          <CheckCircle2 className="mb-1 mr-2 inline text-emerald-500" size={18} />
          Imported {imports.data.imported.length} potential leads; skipped {imports.data.skipped.length}; audits queued {imports.data.auditsQueued}.
          <Link to="/crm" className="ml-2 text-primary underline">Open CRM Pipeline →</Link>
        </div>
      )}

      {data && (
        <>
          <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-border bg-card p-4">
            <div>
              <h3 className="font-bold">{data.total} potential leads · {serviceLabels[serviceFilter]}</h3>
              <p className="text-xs text-muted-foreground">Showing page {data.page} of {totalPages}</p>
            </div>
            <div className="flex flex-wrap gap-2">
              <button
                type="button"
                disabled={!available.length || query.isFetching || imports.isPending}
                className="rounded-xl border border-border px-3 py-2 text-sm disabled:opacity-40"
                onClick={() => setSelected(available.slice(0, 10).map(r => r.business.id))}
              >
                Select top {Math.min(10, available.length)}
              </button>
              <button
                type="button"
                disabled={!selected.length || imports.isPending}
                className={button}
                onClick={() => imports.mutate()}
              >
                Import selected ({selected.length})
              </button>
              <button
                type="button"
                disabled={!rows.length}
                className="rounded-xl border border-border p-3 disabled:opacity-40"
                aria-label="Export visible potential leads"
                onClick={exportRows}
              >
                <ArrowDownToLine size={18} />
              </button>
            </div>
          </div>

          {rows.length === 0 && !query.isFetching && (
            <div className="rounded-2xl border border-dashed border-border p-10 text-center">
              <h3 className="text-lg font-semibold">No verified website opportunities to show</h3>
              <p className="mt-2 text-sm text-muted-foreground">
                The daily scheduler runs at {config ? formatTime12(config.hour, config.minute) : '9:00 AM IST'} for {config?.region ?? 'Kerala'}. Fewer than 20 results means fewer businesses met the contact and website evidence requirements.
                {' Open verification review above to see unresolved checks.'}
              </p>
            </div>
          )}

          <div className="grid min-w-0 gap-4 lg:grid-cols-2">
            {rows.map(row => {
              const b = row.business;
              const isImported = Boolean(row.existingLeadId) || importedIds.includes(b.id);
              const isChecked = selected.includes(b.id);
              const websiteHref = safeHttpUrl(b.website);
              const sourceHref = safeHttpUrl(row.source.url);

              return (
                <article key={b.id} className="min-w-0 space-y-3 rounded-2xl border border-border bg-card p-5">
                  <div className="flex flex-wrap items-start justify-between gap-3">
                    <div className="flex min-w-0 flex-1 items-start gap-3">
                      <input
                        type="checkbox"
                        aria-label={`Select ${b.name}`}
                        disabled={isImported || (!isChecked && selected.length >= 20)}
                        checked={isChecked}
                        onChange={e =>
                          setSelected(prev =>
                            e.target.checked ? [...prev, b.id] : prev.filter(id => id !== b.id)
                          )
                        }
                        className="mt-1.5 h-4 w-4 shrink-0"
                      />
                      <div className="min-w-0">
                        <h4 className="text-lg font-bold">{b.name}</h4>
                        <p className="text-sm text-muted-foreground">
                          {[b.category, row.scheduleMeta?.hubName ?? b.city, row.scheduleMeta?.state].filter(Boolean).join(' · ')}
                        </p>
                      </div>
                    </div>
                    <div className="w-full text-left sm:w-auto sm:max-w-56 sm:text-right">
                      {isPotentialOpportunity(row.recommended) ? <p className="text-sm font-semibold text-primary">{potentialOpportunityLabel}</p> : <>
                        <div className="text-2xl font-bold text-primary">{row.recommended.score}<span className="text-xs text-muted-foreground"> /100</span></div>
                        <span className="text-xs text-muted-foreground">{row.recommended.confidence} confidence</span>
                      </>}
                    </div>
                  </div>

                  <div className="flex flex-wrap gap-2 text-xs">
                    <span className="rounded-full bg-primary/10 px-2.5 py-1 font-medium text-primary">
                      {serviceLabels[row.recommended.service] ?? row.recommended.service}
                    </span>
                    {row.scheduleMeta?.region && (
                      <span className="rounded-full border border-border px-2.5 py-1 text-muted-foreground">
                        {row.scheduleMeta.region}
                      </span>
                    )}
                    {isImported && (
                      <span className="rounded-full bg-emerald-500/15 px-2.5 py-1 font-medium text-emerald-700 dark:text-emerald-300">
                        In CRM
                      </span>
                    )}
                  </div>

                  <div className="space-y-1 text-sm text-muted-foreground">
                    {b.address && <p>{b.address}</p>}
                    <p className="flex flex-wrap gap-x-4 gap-y-1">
                      <span>Phone: {b.phone || 'Not listed'}</span>
                      <span>Email: {b.email || 'Not listed'}</span>
                    </p>
                  </div>

                  <ul className="list-disc space-y-1 pl-5 text-sm text-muted-foreground">
                    {row.recommended.evidence.map((e, i) => (
                      <li key={i}>{e}</li>
                    ))}
                  </ul>
                  {row.qualification && <QualificationChecks proof={row.qualification} />}

                  <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border pt-3 text-xs text-muted-foreground">
                    <div className="flex flex-wrap gap-3">
                      {websiteHref && (
                        <a href={websiteHref} target="_blank" rel="noopener noreferrer" className="inline-flex items-center gap-1 text-primary underline">
                          Website <ExternalLink size={12} />
                        </a>
                      )}
                      {sourceHref && (
                        <a href={sourceHref} target="_blank" rel="noopener noreferrer" className="inline-flex items-center gap-1 text-primary underline">
                          {row.source.provider} <ExternalLink size={12} />
                        </a>
                      )}
                      {row.existingLeadId && (
                        <Link to={`/crm?lead=${row.existingLeadId}`} className="text-primary underline">
                          Open CRM deal
                        </Link>
                      )}
                    </div>
                    {row.scheduleMeta?.discoveredAt && (
                      <span>Captured {new Date(row.scheduleMeta.discoveredAt).toLocaleString()}</span>
                    )}
                  </div>
                </article>
              );
            })}
          </div>

          {totalPages > 1 && (
            <div className="flex items-center justify-center gap-3 pt-2">
              <button
                type="button"
                disabled={page <= 1}
                onClick={() => setPage(p => Math.max(1, p - 1))}
                className="rounded-xl border border-border px-4 py-2 text-sm disabled:opacity-40"
              >
                Previous
              </button>
              <span className="text-sm text-muted-foreground">
                Page {page} of {totalPages}
              </span>
              <button
                type="button"
                disabled={page >= totalPages}
                onClick={() => setPage(p => p + 1)}
                className="rounded-xl border border-border px-4 py-2 text-sm disabled:opacity-40"
              >
                Next
              </button>
            </div>
          )}
        </>
      )}
    </div>
  );
}
