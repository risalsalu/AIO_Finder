import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { RefreshCw, ArrowDownToLine, CalendarClock, Users, Activity, BarChart3, ShieldCheck, Search, Plus, Phone, Mail } from 'lucide-react';
import api from '../lib/axios';
import { apiError, serviceLabels, stageLabels, timelineText } from '../lib/discovery';
import AddClientModal from '../components/crm/AddClientModal';

const card = 'min-w-0 rounded-2xl border border-border bg-card p-5';
const button = 'rounded-xl border border-border px-4 py-2 text-sm disabled:opacity-40';
const when = (value?: string) => value ? new Date(value).toLocaleString() : 'Not set';
interface Page<T> { total: number; page: number; pageSize: number; items: T[] }
interface Account { id: string; name: string; category?: string; city?: string; status: number; reminderDate?: string; phone?: string; email?: string }
interface ActivityRow { id: string; leadId: string; name: string; actionType: string; details: string; createdAt: string }
interface Run { id: string; category: string; latitude: number; longitude: number; radius: number; resultsCount: number; createdAt: string }

function Header({ title, description, children }: { title: string; description: string; children?: React.ReactNode }) {
  return <div className="rounded-2xl border border-primary/20 bg-gradient-to-br from-primary/10 to-card p-6"><h2 className="text-2xl font-bold">{title}</h2><p className="mt-2 text-sm text-muted-foreground">{description}</p>{children}</div>;
}
function Failure({ error }: { error: unknown }) { return <p role="alert" className="rounded-xl border border-red-500/30 p-4 text-red-700 dark:text-red-300">{apiError(error)}</p>; }
function Pages({ page, total, setPage }: { page: number; total: number; setPage: (page: number) => void }) {
  if (!total) return null;
  return <div className="flex justify-between items-center text-sm"><button className={button} disabled={page === 1} onClick={() => setPage(page - 1)}>Previous</button><span>Page {page} of {Math.ceil(total / 25)}</span><button className={button} disabled={page * 25 >= total} onClick={() => setPage(page + 1)}>Next</button></div>;
}
function Empty({ children }: { children: React.ReactNode }) { return <div className="rounded-2xl border border-dashed border-border p-10 text-center text-sm text-muted-foreground">{children}</div>; }

export function Accounts({ clients = false }: { clients?: boolean }) {
  const [page, setPage] = useState(1); const [dueOnly, setDueOnly] = useState(false); const [search, setSearch] = useState(''); const [addOpen, setAddOpen] = useState(false);
  const [editingFollowup, setEditingFollowup] = useState<Record<string, string>>({});
  const client = useQueryClient();
  const query = useQuery<Page<Account>>({ queryKey: ['workspace', 'accounts', clients, dueOnly, page], queryFn: async () => (await api.get('/api/workspace/accounts', { params: { view: clients ? 'clients' : 'followups', dueOnly, page } })).data });
  const invalidateAll = () => {
    for (const key of ['workspace', 'leads', 'prospects', 'lead-details', 'dashboard-summary']) client.invalidateQueries({ queryKey: [key] });
  };
  const clear = useMutation({ mutationFn: (id: string) => api.put(`/api/lead/${id}/reminder`, { reminderDate: null }), onSuccess: invalidateAll });
  const setReminder = useMutation({
    mutationFn: ({ id, reminderDate }: { id: string; reminderDate: string }) =>
      api.put(`/api/lead/${id}/reminder`, { reminderDate: new Date(reminderDate).toISOString() }),
    onSuccess: invalidateAll,
  });
  const changeStage = useMutation({
    mutationFn: ({ id, status }: { id: string; status: number }) => api.put(`/api/lead/${id}/status`, { status }),
    onSuccess: invalidateAll,
  });

  const filteredItems = (query.data?.items ?? []).filter(a => {
    const q = search.trim().toLowerCase();
    if (!q) return true;
    return [a.name, a.category, a.city, a.phone, a.email].some(v => v?.toLowerCase().includes(q));
  });

  return <div className="space-y-5 [overflow-wrap:anywhere]">
    <Header title={clients ? 'Client accounts' : 'Follow-up desk'} description={clients ? 'Manage won clients, update stages, schedule follow-ups, or add new clients directly.' : 'Manage open deal reminders, update stages, and schedule next follow-ups.'}>
      <div className="mt-4 flex flex-wrap items-center gap-3">
        <button type="button" onClick={() => setAddOpen(true)} className="inline-flex items-center gap-1.5 rounded-xl bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:opacity-95">
          <Plus size={16} /> Add Client
        </button>
      </div>
    </Header>
    <div className="flex flex-wrap items-center justify-between gap-3">
      <input
        type="search"
        value={search}
        onChange={e => setSearch(e.target.value)}
        placeholder="Filter by client name, category, city, phone, or email..."
        className="w-full sm:max-w-sm rounded-xl border border-border bg-card px-3 py-2 text-sm"
      />
      {!clients && <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={dueOnly} onChange={e => { setDueOnly(e.target.checked); setPage(1); }} />Due now or overdue</label>}
    </div>
    {query.isPending && <p role="status">Loading accounts…</p>}{query.isError && <Failure error={query.error} />}{clear.isError && <Failure error={clear.error} />}{changeStage.isError && <Failure error={changeStage.error} />}{setReminder.isError && <Failure error={setReminder.error} />}
    {filteredItems.length === 0 && !query.isPending && <Empty>{clients ? 'No client accounts match this view. Click Add Client or mark a deal Won in CRM Pipeline.' : 'No follow-ups match this view. Click Add Client or schedule a follow-up.'}</Empty>}
    <div className="grid gap-4 lg:grid-cols-2">{filteredItems.map(account => <article key={account.id} className={card + ' space-y-4'}>
      <div className="flex items-start justify-between gap-3">
        <div className="flex items-start gap-3 min-w-0">
          {clients ? <Users className="shrink-0 text-primary mt-0.5" size={20} /> : <CalendarClock className="shrink-0 text-primary mt-0.5" size={20} />}
          <div className="min-w-0">
            <h3 className="font-bold truncate">{account.name}</h3>
            <p className="text-xs text-muted-foreground">{[account.category, account.city].filter(Boolean).join(' · ') || 'Client'}</p>
          </div>
        </div>
        <select
          aria-label={`Stage for ${account.name}`}
          value={account.status}
          disabled={changeStage.isPending}
          onChange={e => changeStage.mutate({ id: account.id, status: Number(e.target.value) })}
          className="rounded-lg border border-border bg-background px-2.5 py-1.5 text-xs font-semibold"
        >
          {stageLabels.map((label, idx) => <option key={label} value={idx}>{label}</option>)}
        </select>
      </div>
      <div className="flex flex-wrap gap-4 text-xs text-muted-foreground">
        {account.phone && <span className="inline-flex items-center gap-1"><Phone size={13} />{account.phone}</span>}
        {account.email && <span className="inline-flex items-center gap-1"><Mail size={13} />{account.email}</span>}
      </div>
      <div className="rounded-xl border border-border bg-background/60 p-3 space-y-2">
        <p className="text-xs text-muted-foreground">Follow-up: <span className="font-medium text-foreground">{when(account.reminderDate)}</span></p>
        <div className="flex flex-wrap items-center gap-2">
          <input
            type="datetime-local"
            value={editingFollowup[account.id] ?? (account.reminderDate ? new Date(account.reminderDate).toISOString().slice(0, 16) : '')}
            onChange={e => setEditingFollowup(prev => ({ ...prev, [account.id]: e.target.value }))}
            className="rounded-lg border border-border bg-background px-2.5 py-1.5 text-xs"
          />
          <button
            type="button"
            disabled={setReminder.isPending || !(editingFollowup[account.id] ?? (account.reminderDate ? new Date(account.reminderDate).toISOString().slice(0, 16) : ''))}
            onClick={() => {
              const val = editingFollowup[account.id] ?? (account.reminderDate ? new Date(account.reminderDate).toISOString().slice(0, 16) : '');
              if (val) setReminder.mutate({ id: account.id, reminderDate: val });
            }}
            className="rounded-lg bg-primary px-3 py-1.5 text-xs font-semibold text-primary-foreground disabled:opacity-40"
          >
            Save follow-up
          </button>
          {account.reminderDate && <button disabled={clear.isPending} onClick={() => clear.mutate(account.id)} className="text-xs text-muted-foreground underline">Clear</button>}
        </div>
      </div>
      <div className="flex flex-wrap gap-3">
        <Link to={`/crm?lead=${account.id}`} className="text-sm font-semibold text-primary underline">Open full details & notes</Link>
      </div>
    </article>)}</div>
    {query.data && <Pages page={page} total={query.data.total} setPage={setPage} />}
    <AddClientModal open={addOpen} onClose={() => setAddOpen(false)} defaultStatus={clients ? 6 : 2} />
  </div>;
}

export function ActivityLog() {
  const [page, setPage] = useState(1); const [importsOnly, setImportsOnly] = useState(false);
  const query = useQuery<Page<ActivityRow>>({ queryKey: ['workspace', 'activity', page, importsOnly], queryFn: async () => (await api.get('/api/workspace/activity', { params: { page, importsOnly } })).data });
  return <div className="space-y-5 [overflow-wrap:anywhere]"><Header title="Account activity" description="A chronological record of accessible account changes, sales observations and discovery imports." /><label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={importsOnly} onChange={e => { setImportsOnly(e.target.checked); setPage(1); }} />Discovery imports only</label>
    {query.isPending && <p>Loading activity…</p>}{query.isError && <Failure error={query.error} />}{query.data?.total === 0 && <Empty>No account activity in this view.</Empty>}
    {query.data?.items.map(row => <article key={row.id} className={card}><div className="flex items-center gap-2"><Activity className="text-primary" size={17} /><Link className="font-semibold text-primary" to={`/crm?lead=${row.leadId}`}>{row.name}</Link></div><p className="mt-3 text-sm">{timelineText(row.actionType, row.details)}</p><p className="mt-2 text-xs text-muted-foreground">{row.actionType} · {when(row.createdAt)}</p></article>)}
    {query.data && <Pages page={page} total={query.data.total} setPage={setPage} />}
  </div>;
}

export function SearchRuns() {
  const [page, setPage] = useState(1);
  const query = useQuery<Page<Run>>({ queryKey: ['workspace', 'searches', page], queryFn: async () => (await api.get('/api/workspace/searches', { params: { page } })).data });
  return <div className="space-y-5"><Header title="My search runs" description="Your saved discovery searches. Reopen a search to refresh providers or rank the market for another service." />{query.isPending && <p>Loading searches…</p>}{query.isError && <Failure error={query.error} />}{query.data?.total === 0 && <Empty>No searches yet. <Link className="text-primary underline" to="/discovery">Start discovery</Link></Empty>}
    <div className="grid gap-4 lg:grid-cols-2">{query.data?.items.map(run => <article key={run.id} className={card}><h3 className="flex items-center gap-2 font-bold"><Search size={18} />{run.category}</h3><p className="mt-2 text-sm">{run.resultsCount} listings · {run.radius} km</p><p className="mt-2 text-xs text-muted-foreground">{run.latitude.toFixed(4)}, {run.longitude.toFixed(4)} · {when(run.createdAt)}</p><Link className="mt-4 inline-block text-sm font-semibold text-primary" to={`/discovery?${new URLSearchParams({ category: run.category, latitude: String(run.latitude), longitude: String(run.longitude), radius: String(run.radius) })}`}>Review this market →</Link></article>)}</div>
    {query.data && <Pages page={page} total={query.data.total} setPage={setPage} />}
  </div>;
}

interface Report { totalLeads: number; openLeads: number; won: number; overdue: number; discoveryImports: number; stages: { name: string; count: number }[]; services: { service: string; candidates: number; qualified: number }[]; note: string }
export function SalesReports() {
  const query = useQuery<Report>({ queryKey: ['workspace', 'reports'], queryFn: async () => (await api.get('/api/workspace/reports')).data });
  const data = query.data;
  return <div className="space-y-5"><Header title="Sales reports" description="Pipeline and service-fit counts from actual accessible CRM records." />{query.isPending && <p>Loading reports…</p>}{query.isError && <Failure error={query.error} />}{data && <><div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">{[['Total leads', data.totalLeads], ['Open deals', data.openLeads], ['Won accounts', data.won], ['Overdue', data.overdue]].map(([title, value]) => <div key={title} className={card}><p className="text-sm text-muted-foreground">{title}</p><strong className="mt-2 block text-3xl">{value}</strong></div>)}</div><div className="grid gap-4 xl:grid-cols-2"><section className={card}><h3 className="mb-5 flex items-center gap-2 font-bold"><BarChart3 size={18} />Pipeline stages</h3>{data.stages.map(stage => <div key={stage.name} className="mb-4"><div className="flex justify-between text-sm"><span>{stage.name.replace(/([a-z])([A-Z])/g, '$1 $2')}</span><span>{stage.count}</span></div><div className="mt-2 h-2 rounded-full bg-secondary"><div className="h-2 rounded-full bg-primary" style={{ width: `${100 * stage.count / Math.max(1, data.totalLeads)}%` }} /></div></div>)}</section><section className={card}><h3 className="mb-5 font-bold">Service opportunities</h3>{data.services.map(s => <div key={s.service} className="border-b border-border py-3 text-sm"><p className="font-medium">{serviceLabels[s.service]}</p><p className="text-muted-foreground">{s.candidates} potential fits · {s.qualified} with high-confidence qualification</p></div>)}<p className="mt-4 text-sm">Discovery imports: {data.discoveryImports}</p></section></div><p className="text-xs text-muted-foreground">{data.note}</p></>}</div>;
}

export function ExportCenter() {
  const [format, setFormat] = useState('csv');
  const download = useMutation({ mutationFn: async () => {
    const response = await api.get('/api/lead/export', { params: { format }, responseType: 'blob' });
    const href = URL.createObjectURL(response.data); const anchor = document.createElement('a');
    anchor.href = href; anchor.download = `aio-crm.${format === 'xlsx' ? 'xlsx' : format}`; anchor.click(); setTimeout(() => URL.revokeObjectURL(href), 1000);
  } });
  return <div className="space-y-5"><Header title="Export center" description="Download authorized CRM records for internal work. Public discovery results can be exported from the discovery or library screens." /><section className={card}><h3 className="font-bold">CRM export</h3><p className="my-3 text-sm text-muted-foreground">The current export includes up to 1,000 accessible leads. JSON includes saved activity and evidence. Keep internal exports private.</p><label className="block text-sm">Format<select className="my-3 block rounded-xl border border-border bg-background p-3" value={format} onChange={e => setFormat(e.target.value)}>{['csv', 'xlsx', 'json', 'pdf'].map(f => <option key={f} value={f}>{f.toUpperCase()}</option>)}</select></label><button className={button + ' flex items-center gap-2'} disabled={download.isPending} onClick={() => download.mutate()}><ArrowDownToLine size={18} />{download.isPending ? 'Preparing…' : 'Download CRM export'}</button>{download.isError && <Failure error={download.error} />}{download.isSuccess && <p role="status" className="mt-3 text-sm">Export downloaded.</p>}</section></div>;
}

const playbook: Record<string, [string, string]> = {
  Website: ['A missing recorded website suggests a conversation; it does not prove the business has no website.', 'Confirm their current site and how customers enquire.'],
  WebsiteRedesign: ['Recent saved audit observations about HTTPS and metadata can reveal technical gaps.', 'Confirm customer-facing problems; a metadata audit is not a rendered usability test.'],
  WhatsAppAutomation: ['A detected WhatsApp contact or a booking/enquiry category may fit automation.', 'Ask which repeated tasks consume staff time and how customers opt in.'],
  RestaurantPOS: ['Restaurant, café, bakery and fast-food categories may fit POS products.', 'Ask which POS is already used and what billing, kitchen or stock problems remain.'],
  CustomSoftware: ['Distribution, logistics, wholesale and manufacturing categories may fit operational software.', 'Identify a costly manual workflow and the existing tools.'],
  MobileApp: ['Delivery, fitness, membership or subscription categories may involve repeat customer activity.', 'Confirm a recurring task that justifies a dedicated app.'],
};
export function ServicePlaybook() {
  return <div className="space-y-5"><Header title="Service playbook" description="How the discovery engine finds potential fits, and what your team needs to verify before selling." /><div className="grid gap-4 xl:grid-cols-2">{Object.entries(playbook).map(([service, [signal, question]]) => <article key={service} className={card}><h3 className="font-bold text-primary">{serviceLabels[service]}</h3><p className="mt-3 text-sm">{signal}</p><p className="mt-3 rounded-lg bg-secondary/50 p-3 text-sm">{question}</p></article>)}</div><p className="text-sm text-muted-foreground">Rules v2: category-only signals stay low confidence. Team-confirmed needs receive 80, qualified opportunities 90; won/lost/no-need services are suppressed. Scores are not purchase probabilities. This screen documents the rules; it does not change pricing or activate a trained model.</p></div>;
}

interface Quality { total: number; providerListings: number; unsupportedSources: number; noWebsite: number; noContact: number; duplicates: { name: string; city?: string; count: number }[]; note: string }
export function DataQuality() {
  const query = useQuery<Quality>({ queryKey: ['workspace', 'quality'], queryFn: async () => (await api.get('/api/workspace/quality')).data });
  return <div className="space-y-5"><Header title="Data quality" description="Review listing coverage and possible duplicates without deleting or merging records." />{query.isPending && <p>Loading quality checks…</p>}{query.isError && <Failure error={query.error} />}{query.data && <><div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">{[['Saved businesses', query.data.total], ['Supported provider sources', query.data.providerListings], ['Unsupported / legacy sources', query.data.unsupportedSources], ['Website not recorded', query.data.noWebsite], ['Phone / email not recorded', query.data.noContact]].map(([title, count]) => <div key={title} className={card}><p className="text-sm text-muted-foreground">{title}</p><strong className="mt-2 block text-2xl">{count}</strong></div>)}</div><section className={card}><h3 className="mb-3 font-bold">Possible duplicate names · first 50 groups</h3>{query.data.duplicates.length === 0 && <p className="text-sm text-muted-foreground">No repeated name/city groups detected.</p>}{query.data.duplicates.map((d, index) => <div key={index} className="flex flex-wrap justify-between gap-3 border-b border-border py-3 text-sm"><span>{d.name} · {d.city || 'City unknown'} · {d.count} records</span><Link className="text-primary underline" to={`/directory?search=${encodeURIComponent(d.name)}`}>Review listings</Link></div>)}<p className="mt-4 text-xs text-muted-foreground">{query.data.note}</p></section></>}</div>;
}

interface Operations { database: boolean; queue: { available: boolean; enqueued?: number; processing?: number; failed?: number; succeeded?: number; servers?: number }; savedBusinesses: number; cachedSearches: number; discoverySnapshots: number; serverTime: string; outreachAutomation: string; note: string }
export function Operations() {
  const query = useQuery<Operations>({ queryKey: ['workspace', 'operations'], queryFn: async () => (await api.get('/api/workspace/operations')).data });
  const data = query.data;
  return <div className="space-y-5"><Header title="Jobs & system health" description="Read current job-store statistics and discovery cache counts. No scraper or outreach process starts automatically." /><button className={button + ' flex items-center gap-2'} onClick={() => query.refetch()} disabled={query.isFetching}><RefreshCw size={16} />Refresh status</button>{query.isError && <Failure error={query.error} />}{data && <><div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">{[['Database', data.database ? 'Connected' : 'Unavailable'], ['Job store', data.queue.available ? 'Connected' : 'Unavailable'], ['Active workers / servers', data.queue.servers ?? 'Unknown'], ['Queued jobs', data.queue.enqueued ?? 'Unknown'], ['Processing', data.queue.processing ?? 'Unknown'], ['Failed jobs', data.queue.failed ?? 'Unknown'], ['Saved businesses', data.savedBusinesses], ['Active provider caches', data.cachedSearches], ['Discovery snapshots', data.discoverySnapshots]].map(([title, value]) => <div key={title} className={card}><p className="text-sm text-muted-foreground">{title}</p><strong className="mt-2 block text-2xl">{value}</strong></div>)}</div><p className="text-sm">Outreach automation: {data.outreachAutomation}</p><p className="text-xs text-muted-foreground">{data.note} Checked {when(data.serverTime)}.</p><Link to="/admin" className="text-sm text-primary underline">Open existing administration and logs</Link></>}</div>;
}

interface TeamUser { id: string; email: string; firstName: string; lastName: string; role: string }
export function TeamDirectory() {
  const query = useQuery<TeamUser[]>({ queryKey: ['admin-users'], queryFn: async () => (await api.get('/api/admin/users')).data });
  return <div className="space-y-5"><Header title="Team users" description="Current internal CRM accounts and roles. Lead ownership and administrator permissions are enforced by the API." />{query.isError && <Failure error={query.error} />}{query.isPending && <p>Loading team…</p>}<div className="grid gap-4 xl:grid-cols-2">{query.data?.map(user => <article key={user.id} className={card}><h3 className="flex items-center gap-2 font-bold"><ShieldCheck size={18} />{user.firstName} {user.lastName}</h3><p className="mt-2 break-all text-sm text-muted-foreground">{user.email}</p><p className="mt-3 text-sm">{user.role}</p></article>)}</div><Link to="/admin" className="text-sm text-primary underline">Manage existing user roles in Admin Center</Link></div>;
}
