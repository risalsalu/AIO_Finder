import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Search, Database, ArrowDownToLine, ExternalLink, CheckCircle2, Target, Sparkles } from 'lucide-react';
import api from '../lib/axios';
import { isPotentialOpportunity, opportunityScoreText, potentialOpportunityLabel } from '../lib/opportunity';
import { safeHttpUrl } from '../lib/html';
import { apiError, discoveryCsv, serviceLabels, type DiscoveryResult } from '../lib/discovery';

const field = 'min-w-0 w-full rounded-xl border border-border bg-background px-3 py-2.5 text-sm';
const button = 'rounded-xl bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground disabled:opacity-50';
const categories = ['all', 'restaurant', 'cafe', 'bakery', 'clinic', 'dental clinic', 'salon', 'gym', 'hotel', 'school', 'coaching', 'supermarket', 'electronics', 'travel_agency', 'logistics', 'wholesale'];
const date = (value?: string) => value ? new Date(value).toLocaleString() : 'Unknown — saved listing';

export default function Discovery({ library = false }: { library?: boolean }) {
  const [url] = useSearchParams();
  const initial = { service: 'Website', search: url.get('search') || '', minScore: 0, contactableOnly: false, newOnly: false };
  const [draft, setDraft] = useState(initial);
  const [applied, setApplied] = useState(initial);
  const [category, setCategory] = useState(url.get('category') || 'restaurant');
  const [latitude, setLatitude] = useState(url.get('latitude') || '9.9406');
  const [longitude, setLongitude] = useState(url.get('longitude') || '76.2653');
  const [radius, setRadius] = useState(url.get('radius') || '3');
  const [refresh, setRefresh] = useState(false);
  const [place, setPlace] = useState('');
  const [aiQuery, setAiQuery] = useState('');
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<string[]>([]);
  const [importedIds, setImportedIds] = useState<string[]>([]);
  const client = useQueryClient();
  const saved = useQuery<DiscoveryResult>({ queryKey: ['discovery-library', applied, page], enabled: library,
    queryFn: async () => (await api.get('/api/search/library', { params: { ...applied, page, pageSize: 24 } })).data });
  const search = useMutation<DiscoveryResult>({ mutationFn: async () => (await api.get('/api/search/ranked', {
    params: { category, latitude: Number(latitude), longitude: Number(longitude), radius: Number(radius), service: draft.service,
      minScore: draft.minScore, contactableOnly: draft.contactableOnly, refresh }, timeout: 120000,
  })).data });
  const locations = useMutation<{ displayName: string; latitude: number; longitude: number }[]>({
    mutationFn: async () => (await api.get('/api/location/search', { params: { query: place } })).data,
  });
  const aiParse = useMutation<{ category: string; locationQuery: string; service: string; contactableOnly: boolean }>({
    mutationFn: async () => (await api.post('/api/assistant/parse-search', { query: aiQuery.trim() })).data,
    onSuccess: (data) => {
      if (data.category) setCategory(data.category);
      if (data.service) setDraft(d => ({ ...d, service: data.service, contactableOnly: data.contactableOnly }));
      if (data.locationQuery) {
        setPlace(data.locationQuery);
        api.get('/api/location/search', { params: { query: data.locationQuery } }).then(res => {
          const first = res.data?.[0];
          if (first) { setLatitude(String(first.latitude)); setLongitude(String(first.longitude)); setPlace(first.displayName); }
        }).catch(() => {});
      }
    },
  });
  const result = library ? saved.data : search.data;
  const busy = library ? saved.isFetching : search.isPending;
  const failure = library ? saved.error : search.error;
  const imports = useMutation<{ imported: { businessId: string; leadId: string }[]; skipped: { businessId: string; reason: string }[]; auditsQueued: number }>({
    mutationFn: async () => (await api.post('/api/search/import', { businessIds: selected, service: applied.service,
      minimumScore: applied.minScore, runId: result?.runId ?? null })).data,
    onSuccess: response => {
      setImportedIds(ids => [...new Set([...ids, ...response.imported.map(r => r.businessId)])]); setSelected([]);
      for (const key of ['leads', 'prospects', 'dashboard-summary', 'workspace', 'discovery-library']) client.invalidateQueries({ queryKey: [key] });
    },
  });
  const rows = result?.items ?? [];
  const available = rows.filter(r => !r.existingLeadId && !importedIds.includes(r.business.id));
  const exportRows = () => {
    const blob = new Blob(['\ufeff' + discoveryCsv(rows)], { type: 'text/csv;charset=utf-8' });
    const href = URL.createObjectURL(blob); const anchor = document.createElement('a');
    anchor.href = href; anchor.download = 'aio-discovery-visible.csv'; anchor.click(); setTimeout(() => URL.revokeObjectURL(href), 1000);
  };
  return <div className="min-w-0 space-y-6 pb-8 [overflow-wrap:anywhere]">
    <section className="rounded-2xl border border-primary/20 bg-gradient-to-br from-primary/15 to-card p-6">
      <div className="flex items-center gap-2 text-sm font-semibold text-primary">{library ? <Database size={18} /> : <Target size={18} />} DISCOVERY WORKSPACE</div>
      <h2 className="mt-3 text-3xl font-bold">{library ? 'Your business library' : 'Discover businesses with a reason to talk'}</h2>
      <p className="mt-2 max-w-3xl text-muted-foreground">{library ? 'Review saved provider listings, compare service fit and import selected businesses.' : 'Choose a market, review service opportunities and bring selected prospects into your CRM with source evidence.'}</p>
      <p className="mt-3 text-sm text-muted-foreground">Priority scores indicate potential fit. Confirm needs, budget and buying timeline with the business. No outreach is sent.</p>
      <Link to={library ? '/discovery' : '/directory'} className="mt-4 inline-block text-sm font-semibold text-primary">{library ? 'Search live providers →' : 'Browse saved businesses →'}</Link>
    </section>
    {!library && <section className="rounded-2xl border border-primary/25 bg-primary/5 p-5 space-y-3">
      <label className="flex items-center gap-1.5 text-sm font-semibold text-primary"><Sparkles size={16} /> Ask AI to fill your search</label>
      <form className="flex flex-col gap-2 sm:flex-row" onSubmit={e => { e.preventDefault(); if (aiQuery.trim().length >= 3) aiParse.mutate(); }}>
        <input aria-label="AI search query" className={field} value={aiQuery} onChange={e => setAiQuery(e.target.value)} placeholder="e.g. Find dental clinics in Kochi with phone number that need a website" minLength={3} maxLength={400} />
        <button className={button + ' shrink-0'} disabled={aiParse.isPending}>{aiParse.isPending ? 'Thinking…' : '✨ Fill with AI'}</button>
      </form>
      {aiParse.isError && <p role="alert" className="text-xs text-red-600 dark:text-red-300">{apiError(aiParse.error)}</p>}
      {aiParse.isSuccess && <p role="status" className="text-xs text-emerald-700 dark:text-emerald-300">Filters updated by AI! Click "Find & rank businesses" below to run.</p>}
    </section>}
    {!library && <section className="rounded-2xl border border-border bg-card p-5 space-y-3">
      <label className="block text-sm font-medium">Find a city or area</label>
      <form className="flex flex-col gap-2 sm:flex-row" onSubmit={e => { e.preventDefault(); if (place.trim()) locations.mutate(); }}>
        <input aria-label="City or area" className={field} value={place} onChange={e => setPlace(e.target.value)} placeholder="For example, Kochi, Kerala" required />
        <button className={button + ' shrink-0'} disabled={locations.isPending}>Find location</button>
      </form>
      {locations.isError && <p role="alert" className="text-sm text-red-600 dark:text-red-300">Location lookup failed. You can enter coordinates below.</p>}
      {locations.data?.map((location, index) => <button key={index} type="button" className="block w-full rounded-lg border border-border p-3 text-left text-sm hover:bg-secondary" onClick={() => { setLatitude(String(location.latitude)); setLongitude(String(location.longitude)); setPlace(location.displayName); locations.reset(); }}>{location.displayName}</button>)}
      <p className="text-xs text-muted-foreground">The initial coordinates are a Kochi example. No search runs until you submit.</p>
    </section>}
    <form className="grid gap-4 rounded-2xl border border-border bg-card p-5 sm:grid-cols-2 xl:grid-cols-4" onSubmit={e => {
      e.preventDefault(); setApplied({ ...draft }); setPage(1); setSelected([]); setImportedIds([]); imports.reset();
      if (!library) search.mutate();
    }}>
      <label className="text-sm">Target service<select className={field} value={draft.service} onChange={e => setDraft({ ...draft, service: e.target.value })}>{Object.entries(serviceLabels).map(([key, label]) => <option key={key} value={key}>{label}</option>)}</select></label>
      {library ? <label className="text-sm">Business, category or city<input className={field} value={draft.search} onChange={e => setDraft({ ...draft, search: e.target.value })} placeholder="Search the library" /></label> : <>
        <label className="text-sm">Search keyword or category<input list="discovery-categories" required maxLength={100} className={field} value={category} onChange={e => setCategory(e.target.value)} placeholder="e.g. all, furniture, clinic, bakery" /><datalist id="discovery-categories">{categories.map(c => <option key={c} value={c} />)}</datalist></label>
        <label className="text-sm">Latitude<input type="number" step="any" min={-90} max={90} required className={field} value={latitude} onChange={e => setLatitude(e.target.value)} /></label>
        <label className="text-sm">Longitude<input type="number" step="any" min={-180} max={180} required className={field} value={longitude} onChange={e => setLongitude(e.target.value)} /></label>
        <label className="text-sm">Radius (km)<input type="number" step="0.1" min={0.1} max={100} required className={field} value={radius} onChange={e => setRadius(e.target.value)} /></label>
      </>}
      <label className="text-sm">Minimum priority<select className={field} value={draft.minScore} onChange={e => setDraft({ ...draft, minScore: Number(e.target.value) })}>{[0, 30, 40, 60, 80].map(score => <option key={score} value={score}>{score === 0 ? 'All scores' : `${score}+ / 100`}</option>)}</select></label>
      <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={draft.contactableOnly} onChange={e => setDraft({ ...draft, contactableOnly: e.target.checked })} />Has phone or email</label>
      {library ? <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={draft.newOnly} onChange={e => setDraft({ ...draft, newOnly: e.target.checked })} />Not yet in CRM</label> : <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={refresh} onChange={e => setRefresh(e.target.checked)} />Refresh providers, bypass cache</label>}
      <button disabled={busy || imports.isPending} className={button + ' flex items-center justify-center gap-2'}><Search size={16} />{busy ? 'Loading…' : library ? 'Apply filters' : 'Find & rank businesses'}</button>
    </form>
    {failure && <p role="alert" className="rounded-xl border border-red-500/30 bg-red-500/10 p-4 text-red-700 dark:text-red-300">{apiError(failure)}</p>}
    {imports.isError && <p role="alert" className="text-red-700 dark:text-red-300">{apiError(imports.error)} Your existing CRM records remain available.</p>}
    {imports.data && <div role="status" className="rounded-xl border border-emerald-500/30 bg-emerald-500/10 p-4 text-sm"><CheckCircle2 className="mb-2 text-emerald-500" size={20} />Imported {imports.data.imported.length}; skipped {imports.data.skipped.length}; audits queued {imports.data.auditsQueued}. No messages sent.{imports.data.skipped.map((s, i) => <p key={i}>{s.reason}</p>)}<Link to="/crm" className="ml-2 text-primary underline">Open CRM Pipeline</Link></div>}
    {result && <>
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-border bg-card p-4">
        <div><h3 className="font-bold">{result.total} matches · {serviceLabels[applied.service]}</h3><p className="text-xs text-muted-foreground">{library ? 'Saved listings; original freshness unknown' : `${result.fromCache ? 'Cached provider search' : 'Provider search'} · ${date(result.observedAt)}`}</p></div>
        <div className="flex flex-wrap gap-2"><button type="button" disabled={!available.length || busy || imports.isPending} className="rounded-xl border border-border px-3 py-2 text-sm disabled:opacity-40" onClick={() => setSelected(available.slice(0, 10).map(r => r.business.id))}>Select top {Math.min(10, available.length)}</button><button type="button" disabled={!selected.length || busy || imports.isPending} className={button} onClick={() => imports.mutate()}>Import selected ({selected.length})</button><button type="button" disabled={!rows.length} className="rounded-xl border border-border p-3 disabled:opacity-40" aria-label="Export visible listings" onClick={exportRows}><ArrowDownToLine size={18} /></button></div>
      </div>
      <p className="text-xs text-muted-foreground">{result.notice}{result.limited ? ' Showing the top 250; narrow your search for more targeted results.' : ''} Select up to 20 listings per import.</p>
      {rows.length === 0 && !busy && <div className="rounded-2xl border border-dashed border-border p-10 text-center">No matching provider listings. Try another area, category or lower score. Missing results are never replaced with invented businesses.</div>}
      <div className="grid min-w-0 gap-4 lg:grid-cols-2">
        {rows.map(row => {
          const b = row.business; const opportunity = row.recommended; const imported = !!row.existingLeadId || importedIds.includes(b.id);
          return <article key={b.id} className="min-w-0 rounded-2xl border border-border bg-card p-5 space-y-4">
            <div className="flex items-start gap-3"><input aria-label={`Select ${b.name}`} type="checkbox" className="mt-2" disabled={imported || busy || imports.isPending || selected.length >= 20 && !selected.includes(b.id)} checked={selected.includes(b.id)} onChange={e => setSelected(ids => e.target.checked ? [...ids, b.id] : ids.filter(id => id !== b.id))} /><div className="min-w-0 flex-1"><h3 className="text-lg font-bold">{b.name}</h3><p className="text-xs text-muted-foreground">{[b.category, b.city].filter(Boolean).join(' · ')}{b.distance != null ? ` · ${b.distance.toFixed(2)} km` : ''}</p></div>{!isPotentialOpportunity(opportunity) && <div className="shrink-0 text-right"><strong className="text-2xl text-primary">{opportunity.score}</strong><span className="text-xs text-muted-foreground">/100</span></div>}</div>
            <div className="flex flex-wrap gap-2 text-xs"><span className="rounded-full bg-primary/10 px-3 py-1 text-primary">{serviceLabels[opportunity.service]}</span><span className="rounded-xl bg-secondary px-3 py-1">{isPotentialOpportunity(opportunity) ? potentialOpportunityLabel : `${opportunity.confidence} confidence`}</span>{imported && <span className="rounded-full bg-emerald-500/10 px-3 py-1 text-emerald-700 dark:text-emerald-300">In CRM</span>}</div>
            <ul className="list-disc space-y-1 pl-4 text-sm text-muted-foreground">{opportunity.evidence.map((e, i) => <li key={i}>{e}</li>)}</ul>
            <p className="rounded-xl bg-secondary/50 p-3 text-sm"><strong>Qualify next: </strong>{opportunity.nextQuestion}</p>
            <div className="space-y-1 text-sm text-muted-foreground">{b.address && <p>{b.address}</p>}{b.phone && <p>Phone: {b.phone}</p>}{b.email && <p>Email: {b.email}</p>}{!row.hasContact && <p>No usable phone or email recorded.</p>}</div>
            <div className="flex flex-wrap gap-4 text-sm"><a className="flex items-center gap-1 text-primary underline" href={safeHttpUrl(row.source.url)} target="_blank" rel="noopener noreferrer">{row.source.provider} source <ExternalLink size={13} /></a>{safeHttpUrl(b.website) && <a className="text-primary underline" href={safeHttpUrl(b.website)} target="_blank" rel="noopener noreferrer">Website</a>}{row.existingLeadId && <Link className="text-primary underline" to={`/crm?lead=${row.existingLeadId}`}>Open account</Link>}</div>
            <details className="text-xs"><summary className="cursor-pointer py-2 font-medium">Compare all services</summary><div className="mt-2 space-y-2">{row.opportunities.map(o => <p key={o.service}>{serviceLabels[o.service]}: {opportunityScoreText(o)}{!isPotentialOpportunity(o) && ` · ${o.confidence}`} </p>)}</div></details>
          </article>;
        })}
      </div>
      {library && result.total > 24 && <div className="flex items-center justify-between text-sm"><button className="rounded-xl border border-border px-4 py-2 disabled:opacity-40" disabled={page === 1 || busy} onClick={() => { setPage(p => p - 1); setSelected([]); }}>Previous</button><span>Page {page} of {Math.ceil(result.total / 24)}</span><button className="rounded-xl border border-border px-4 py-2 disabled:opacity-40" disabled={page * 24 >= result.total || busy} onClick={() => { setPage(p => p + 1); setSelected([]); }}>Next</button></div>}
    </>}
  </div>;
}
