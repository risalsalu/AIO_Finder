import { useState } from 'react';
import { isPotentialOpportunity, potentialOpportunityLabel } from '../lib/opportunity';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { Target, CheckCircle, Clock, Search, ArrowRight } from 'lucide-react';
import api from '../lib/axios';
import { safeHttpUrl } from '../lib/html';

const services: Record<string, string> = { Website: 'Website development', WebsiteRedesign: 'Website redesign', WhatsAppAutomation: 'WhatsApp automation', RestaurantPOS: 'Restaurant POS', CustomSoftware: 'Custom software', MobileApp: 'Mobile application' };
const outcomes: Record<string, string> = { NeedConfirmed: 'Need confirmed', NoNeed: 'No current need', Contacted: 'Contacted', NoResponse: 'No response', Qualified: 'Qualified', DemoBooked: 'Demo booked', ProposalSent: 'Proposal sent', Won: 'Won', Lost: 'Lost' };
interface Opportunity { service: string; score: number; confidence: string; evidence: string[]; nextQuestion: string }
interface Observation { service: string; outcome: string; evidence: string; sourceUrl?: string }
interface Prospect { id: string; status: number; reminderDate?: string; business: { name: string; category?: string; city?: string; isDemo: boolean }; opportunities: Opportunity[]; history: { id: string; createdAt: string; observation: Observation }[]; discoveryEvidence?: { service: string; score: number; confidence: string; provider: string; sourceUrl: string; observedAt?: string; evidence: string[] } }
interface Result { total: number; modelStatus: string; items: Prospect[] }
const inputClass = 'w-full min-w-0 rounded-xl border border-border bg-background px-3 py-2 text-sm';

function Qualification({ lead, service }: { lead: Prospect; service: string }) {
  const client = useQueryClient();
  const [outcome, setOutcome] = useState('NeedConfirmed');
  const [evidence, setEvidence] = useState('');
  const [sourceUrl, setSourceUrl] = useState('');
  const save = useMutation({ mutationFn: () => api.post(`/api/prospects/${lead.id}/observations`, { service, outcome, evidence, sourceUrl: sourceUrl || null }), onSuccess: () => { setEvidence(''); setSourceUrl(''); client.invalidateQueries({ queryKey: ['prospects'] }); client.invalidateQueries({ queryKey: ['lead-details', lead.id] }); } });
  return <form className="space-y-3 border-t border-border pt-4" onSubmit={e => { e.preventDefault(); save.mutate(); }}>
    <h4 className="font-semibold">Record sales evidence · {services[service]}</h4>
    <label className="block text-sm">Outcome<select className={inputClass} value={outcome} onChange={e => setOutcome(e.target.value)}>{Object.entries(outcomes).map(([key, label]) => <option key={key} value={key}>{label}</option>)}</select></label>
    <label className="block text-sm">Evidence or reason<textarea required minLength={5} maxLength={400} className={inputClass} value={evidence} onChange={e => setEvidence(e.target.value)} placeholder="What did the business confirm? Include the conversation date or source." /></label>
    <label className="block text-sm">Source URL (optional)<input type="url" maxLength={400} className={inputClass} value={sourceUrl} onChange={e => setSourceUrl(e.target.value)} placeholder="https://…" /></label>
    <p className="text-xs text-muted-foreground">Team-reported evidence. Saves an activity record; update the overall deal stage in CRM Pipeline.</p>
    {save.isError && <p role="alert" className="rounded-lg border border-red-500/40 bg-red-500/10 p-3 text-red-700 dark:text-red-300">Could not save. Check the evidence and HTTP(S) source, then retry.</p>}
    {save.isSuccess && <p role="status" className="text-emerald-700 dark:text-emerald-300">Observation saved.</p>}
    <button disabled={save.isPending} className="rounded-xl bg-primary px-4 py-2 text-primary-foreground disabled:opacity-50">{save.isPending ? 'Saving…' : 'Save observation'}</button>
  </form>;
}

export default function Prospects() {
  const [service, setService] = useState('Website');
  const [search, setSearch] = useState('');
  const [confidence, setConfidence] = useState('');
  const [minScore, setMinScore] = useState(0);
  const [bestOnly, setBestOnly] = useState(false);
  const [dueOnly, setDueOnly] = useState(false);
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<string | null>(null);
  const params = { service, search, confidence: confidence || undefined, minScore, bestOnly, dueOnly, page, pageSize: 12 };
  const query = useQuery<Result>({ queryKey: ['prospects', params], queryFn: async () => (await api.get('/api/prospects', { params })).data });
  const reset = () => { setPage(1); setSelected(null); };
  return <div className="min-w-0 space-y-6 pb-8 [overflow-wrap:anywhere]">
    <section className="rounded-2xl border border-primary/20 bg-gradient-to-br from-primary/15 via-card to-card p-6 md:p-8">
      <div className="flex items-center gap-2 text-primary text-sm font-semibold"><Target size={18} /> COMPANY SALES WORKSPACE</div>
      <h2 className="mt-3 text-3xl font-bold tracking-tight">Find your next conversation</h2>
      <p className="mt-2 max-w-2xl text-muted-foreground">Prioritize businesses by service fit, inspect the evidence, and turn conversations into a reliable sales history.</p>
      <div className="mt-5 flex flex-wrap gap-3 text-sm"><span className="rounded-full border border-border bg-background/70 px-3 py-1">Rules v1 · priority scores, not purchase probabilities</span><Link className="flex items-center gap-1 text-primary" to="/crm">Open deal pipeline <ArrowRight size={16} /></Link></div>
    </section>
    <div className="grid gap-4 lg:grid-cols-3">
      {[{ icon: Target, title: 'Matching prospects', value: query.data?.total ?? '—' }, { icon: CheckCircle, title: 'Scoring approach', value: 'Evidence first' }, { icon: Clock, title: 'Model readiness', value: 'Collecting outcomes' }].map(({ icon: Icon, title, value }) => <div key={title} className="rounded-2xl border border-border bg-card p-5"><div className="flex items-center gap-2 text-muted-foreground text-sm"><Icon size={16} />{title}</div><div className="mt-2 text-xl font-bold">{value}</div></div>)}
    </div>
    <section aria-label="Prospect filters" className="grid gap-4 rounded-2xl border border-border bg-card p-5 sm:grid-cols-2 xl:grid-cols-4">
      <label className="text-sm">Service<select className={inputClass} value={service} onChange={e => { setService(e.target.value); reset(); }}>{Object.entries(services).map(([key, label]) => <option key={key} value={key}>{label}</option>)}</select></label>
      <label className="text-sm">Business, category or city<div className="relative"><Search className="absolute right-3 top-3 text-muted-foreground" size={15} /><input className={inputClass} value={search} onChange={e => { setSearch(e.target.value); reset(); }} placeholder="Search prospects" /></div></label>
      <label className="text-sm">Evidence confidence<select className={inputClass} value={confidence} onChange={e => { setConfidence(e.target.value); reset(); }}><option value="">All confidence levels</option>{['Low', 'Medium', 'High'].map(c => <option key={c}>{c}</option>)}</select></label>
      <label className="text-sm">Minimum priority<select className={inputClass} value={minScore} onChange={e => { setMinScore(Number(e.target.value)); reset(); }}>{[0, 40, 60, 80].map(n => <option key={n} value={n}>{n === 0 ? 'All scores' : `${n}+ / 100`}</option>)}</select></label>
      <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={bestOnly} onChange={e => { setBestOnly(e.target.checked); reset(); }} />Best prospects (60+, open deals)</label>
      <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={dueOnly} onChange={e => { setDueOnly(e.target.checked); reset(); }} />Follow-up due</label>
    </section>
    {query.isError && <div role="alert" className="rounded-xl border border-destructive p-5">Could not load prospects. <button onClick={() => query.refetch()} className="underline">Retry</button></div>}
    {query.isPending && <p role="status">Loading prospects…</p>}
    {query.data?.total === 0 && <div className="rounded-2xl border border-dashed border-border p-10 text-center"><h3 className="text-lg font-semibold">No prospects match these filters</h3><p className="mt-2 text-muted-foreground">Lower the score threshold or record confirmed needs. New businesses start with limited evidence.</p><Link to="/search" className="mt-4 inline-block text-primary">Discover businesses →</Link></div>}
    <div className="grid min-w-0 items-start gap-4 lg:grid-cols-2">
      {query.data?.items.map(lead => {
        const opportunity = lead.opportunities.find(o => o.service === service)!;
        return <article key={lead.id} className="min-w-0 rounded-2xl border border-border bg-card p-5 space-y-4">
          <div className="flex justify-between gap-3"><div className="min-w-0 flex-1"><h3 className="text-lg font-bold">{lead.business.name}</h3><p className="text-sm text-muted-foreground">{[lead.business.category, lead.business.city].filter(Boolean).join(' · ')}{lead.business.isDemo ? ' · Demo' : ''}</p></div><div className="max-w-56 text-right">{isPotentialOpportunity(opportunity) ? <p className="text-sm font-semibold text-primary">{potentialOpportunityLabel}</p> : <><div className="text-2xl font-bold text-primary">{opportunity.score}<span className="text-xs text-muted-foreground"> /100</span></div><span className="text-xs">{opportunity.confidence} confidence</span></>}</div></div>
          {!isPotentialOpportunity(opportunity) && <div className="h-1.5 rounded-full bg-secondary"><div className="h-full rounded-full bg-primary" style={{ width: `${opportunity.score}%` }} /></div>}
          <ul className="space-y-1 text-sm text-muted-foreground list-disc pl-5">{opportunity.evidence.map((e, i) => <li key={i}>{e}</li>)}</ul>
          {lead.discoveryEvidence && <div className="rounded-xl border border-border p-3 text-xs space-y-2">
            <p className="font-semibold">Imported discovery evidence · {services[lead.discoveryEvidence.service]}</p>
            <p>At import: {lead.discoveryEvidence.score}/100 · {lead.discoveryEvidence.confidence} confidence. This is a potential fit, not a confirmed buying need.</p>
            <p className="text-muted-foreground">{lead.discoveryEvidence.evidence.join(' ')}</p>
            <p className="text-muted-foreground">Provider observed: {lead.discoveryEvidence.observedAt ? new Date(lead.discoveryEvidence.observedAt).toLocaleString() : 'Unknown — saved listing'}</p>
            {safeHttpUrl(lead.discoveryEvidence.sourceUrl) && <a href={safeHttpUrl(lead.discoveryEvidence.sourceUrl)} target="_blank" rel="noopener noreferrer" className="inline-block py-1 text-primary underline">{lead.discoveryEvidence.provider} source</a>}
            <Link to={`/crm?lead=${lead.id}`} className="ml-3 inline-block py-1 text-primary underline">Open account</Link>
          </div>}
          <div className="rounded-xl bg-secondary/50 p-3 text-sm"><span className="font-semibold">Ask next: </span>{opportunity.nextQuestion}</div>
          {lead.reminderDate && <p className="text-xs text-muted-foreground">Follow-up: {new Date(lead.reminderDate).toLocaleDateString()}</p>}
          <button aria-expanded={selected === lead.id} onClick={() => setSelected(selected === lead.id ? null : lead.id)} className="min-h-11 text-sm font-semibold text-primary">{selected === lead.id ? 'Close qualification' : 'Qualify & record outcome'}</button>
          {selected === lead.id && <><Qualification key={`${lead.id}-${service}`} lead={lead} service={service} />
            <div className="border-t border-border pt-3">
              <h4 className="font-semibold text-sm">Sales history</h4>
              {lead.history.length === 0 && <p className="text-sm text-muted-foreground">No observations yet.</p>}
              {lead.history.slice(0, 10).map(h => <div key={h.id} className="mt-3 text-sm">
                <p className="font-medium">{services[h.observation.service]} · {outcomes[h.observation.outcome]}</p>
                <p className="text-muted-foreground">{h.observation.evidence}</p>
                {safeHttpUrl(h.observation.sourceUrl) && <a className="block py-1 text-primary underline" href={safeHttpUrl(h.observation.sourceUrl)} target="_blank" rel="noopener noreferrer">View evidence source</a>}
                <time className="text-xs text-muted-foreground">{new Date(h.createdAt).toLocaleString()}</time>
              </div>)}
            </div>
          </>}
        </article>;
      })}
    </div>
    {!!query.data?.total && <div className="flex justify-between items-center text-sm"><button disabled={page === 1} onClick={() => setPage(p => p - 1)} className="rounded-xl border border-border px-4 py-2 disabled:opacity-40">Previous</button><span>Page {page} of {Math.ceil(query.data.total / 12)}</span><button disabled={page * 12 >= query.data.total} onClick={() => setPage(p => p + 1)} className="rounded-xl border border-border px-4 py-2 disabled:opacity-40">Next</button></div>}
  </div>;
}
