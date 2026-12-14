import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQuery } from '@tanstack/react-query';
import { ArrowRight, Copy, Phone, Search } from 'lucide-react';
import api from '../lib/axios';
import { useAuth } from '../context/AuthContext';
import { COMPANY_META } from '../lib/companies';
import SalesTools, { DailyShortlist } from '../components/crm/SalesTools';
import SaveReviewButton from '../components/crm/SaveReviewButton';

interface Lead {
  id: string; status: number; reminderDate?: string;
  business: { name: string; category: string; city?: string; website?: string; phone?: string;
    websiteAnalysis?: { hasHttps: boolean; mobileFriendly: boolean; responsive: boolean } };
}
interface Draft { salesHook: string; recommendedService: string; whatsappPitch: string; emailSubject: string; emailBody: string; callOpener: string }

export default function SalesDesk() {
  const { activeCompany } = useAuth();
  const [search, setSearch] = useState('');
  const [filter, setFilter] = useState('open');
  const [selected, setSelected] = useState<Lead | null>(null);
  const [copied, setCopied] = useState(false);
  const [consent, setConsent] = useState(false);
  const leads = useQuery<Lead[]>({ queryKey: ['sales-desk'], queryFn: async () => (await api.get('/api/lead?pageSize=200')).data });
  const draft = useMutation<Draft, Error, string>({ mutationFn: async id => (await api.post('/api/assistant/lead-pitch', { leadId: id })).data });
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => { const timer = window.setInterval(() => setNow(Date.now()), 60000); return () => window.clearInterval(timer); }, []);
  const rows = (leads.data ?? []).filter(lead => {
    const b = lead.business;
    const matches = `${b.name} ${b.category} ${b.city ?? ''}`.toLowerCase().includes(search.toLowerCase());
    return matches && lead.status < 7 && (filter === 'open' || (filter === 'website' && !b.website?.trim()) ||
      (filter === 'followup' && !!lead.reminderDate && new Date(lead.reminderDate).getTime() <= now) ||
      (filter === 'repair' && !!b.website && !!b.websiteAnalysis && (!b.websiteAnalysis.hasHttps || (!b.websiteAnalysis.mobileFriendly && !b.websiteAnalysis.responsive))));
  }).sort((a, b) => Number(!!b.reminderDate && new Date(b.reminderDate).getTime() <= now) - Number(!!a.reminderDate && new Date(a.reminderDate).getTime() <= now));
  return <div className="max-w-7xl mx-auto space-y-6">
    <header className="border-b border-border pb-6 flex flex-wrap items-end justify-between gap-4">
      <div><p className="text-xs uppercase tracking-widest text-primary font-semibold mb-2">{activeCompany ? COMPANY_META[activeCompany].name : 'AIO Finder'} / Sales</p>
        <h1 className="text-3xl font-semibold tracking-tight">Your next conversation starts here.</h1>
        <p className="text-muted-foreground mt-2">Find a real need. Start a conversation. Keep the next step clear.</p></div>
      <Link to="/discovery" className="bg-primary text-primary-foreground rounded-lg px-4 py-3 inline-flex gap-2 items-center text-sm font-semibold"><Search size={16} />Find businesses</Link>
    </header>
    <label className="flex items-start gap-3 rounded-xl border border-border bg-card p-4 text-sm text-muted-foreground"><input type="checkbox" checked={consent} onChange={e => setConsent(e.target.checked)} className="mt-1" /><span><strong className="text-foreground">Optional AI assistance.</strong> I agree to send the selected CRM facts, notes and proposal entries (or up to 10 shortlisted lead snippets for a briefing) to Google Gemini. Usage may incur charges. All outputs are drafts for review; messages and CRM records stay unchanged.</span></label>
    <DailyShortlist consent={consent} select={lead => { const found = leads.data?.find(l => l.id === lead.id); setSelected(found ?? { id: lead.id, status: 1, business: { name: lead.name, category: lead.category ?? '', city: lead.city } }); setCopied(false); draft.mutate(lead.id); }} />
    <div className="hidden md:grid md:grid-cols-3 gap-3">{[
      ['01', 'Find the right business', 'Search by city and business type. Save promising leads.'],
      ['02', 'Lead with the evidence', 'Use a listed website gap or ask about a relevant service.'],
      ['03', 'Keep the conversation moving', 'Log the response, update the stage and set a follow-up.'],
    ].map(([n, title, text]) => <div key={n} className="bg-card rounded-xl border border-border p-5"><span className="text-xs font-mono text-primary">{n}</span><h2 className="font-semibold mt-3">{title}</h2><p className="text-sm text-muted-foreground mt-1">{text}</p></div>)}</div>
    <div className="grid lg:grid-cols-2 gap-6 items-start">
      <section className="bg-card border border-border rounded-xl overflow-hidden">
        <div className="p-5 border-b border-border space-y-3"><h2 className="font-semibold">Work your leads</h2><input aria-label="Search sales leads" placeholder="Business, category or city" value={search} onChange={e => setSearch(e.target.value)} className="w-full bg-background border border-border rounded-lg px-3 py-2 text-sm" />
          <div className="flex flex-wrap gap-2">{[['open','Open leads'],['followup','Follow-ups due'],['website','No listed website'],['repair','Audit gaps']].map(([value,label]) => <button key={value} onClick={() => setFilter(value)} className={`px-3 py-2 rounded-lg text-xs font-semibold ${filter === value ? 'bg-primary text-primary-foreground' : 'bg-secondary text-secondary-foreground'}`}>{label}</button>)}</div>
        </div>
        {leads.isPending ? <p className="p-5 text-sm" role="status">Loading leads…</p> : leads.isError ? <div className="p-5" role="alert">Couldn't load leads. <button onClick={() => leads.refetch()} className="underline">Try again</button></div> : <>
          <div className="max-h-[560px] overflow-y-auto divide-y divide-border">{rows.map(lead => <button key={lead.id} onClick={() => { setSelected(lead); setCopied(false); draft.mutate(lead.id); }} className={`w-full text-left p-5 hover:bg-secondary/50 flex justify-between gap-3 ${selected?.id === lead.id ? 'bg-secondary' : ''}`}>
            <div><p className="font-semibold">{lead.business.name}</p><p className="text-xs text-muted-foreground mt-1">{lead.business.category} · {lead.business.city || 'City not listed'}</p></div><ArrowRight size={18} className="shrink-0 text-primary" />
          </button>)}{rows.length === 0 && <p className="p-6 text-sm text-muted-foreground">No matching open leads. Find businesses or adjust your filters.</p>}</div>
          <p className="px-5 py-3 border-t border-border text-xs text-muted-foreground">Showing {rows.length} matches from the latest {leads.data?.length ?? 0} leads (up to 200). Due reminders appear first.</p>
        </>}
      </section>
      <section className="bg-card border border-border rounded-xl p-6 space-y-5" aria-live="polite">
        {!selected ? <div className="py-16 text-center"><Phone className="mx-auto text-primary mb-4" /><h2 className="font-semibold text-lg">Choose a lead to prepare outreach</h2><p className="text-sm text-muted-foreground mt-2">A practical draft from saved facts, with your company name.</p></div> : <>
          <div><p className="text-xs text-primary font-semibold uppercase tracking-wider">Conversation brief</p><h2 className="text-xl font-semibold mt-2">{selected.business.name}</h2></div>
          {draft.isPending && <p role="status">Preparing your brief…</p>}
          {draft.isError && <p role="alert">Couldn't prepare the draft. Select the lead to try again.</p>}
          {draft.data && !draft.isPending && !draft.isError && <>
            <div className="border-l-2 border-primary pl-4"><p className="font-semibold">{draft.data.recommendedService}</p><p className="text-sm text-muted-foreground mt-2">{draft.data.salesHook}</p></div>
            <div><h3 className="text-sm font-semibold mb-2">Message draft</h3><p className="bg-background border border-border rounded-lg p-4 whitespace-pre-wrap text-sm leading-relaxed">{draft.data.whatsappPitch}</p></div>
            <button className="inline-flex items-center gap-2 text-sm text-primary font-semibold" onClick={async () => { try { await navigator.clipboard.writeText(draft.data!.whatsappPitch); setCopied(true); } catch { setCopied(false); } }}><Copy size={16} />{copied ? 'Copied' : 'Copy message'}</button>
            <SaveReviewButton key={selected.id} kind="message" title={`Outreach for ${selected.business.name}`} body={draft.data.whatsappPitch} leadId={selected.id} />
            <details className="text-sm"><summary className="cursor-pointer font-semibold">Call opener & email</summary><p className="mt-3">{draft.data.callOpener}</p><p className="font-semibold mt-4">{draft.data.emailSubject}</p><p className="whitespace-pre-wrap mt-2">{draft.data.emailBody}</p></details>
            <p className="text-xs text-muted-foreground">Review the saved facts before contacting the owner. Category fit is a conversation starter. No message has been sent.</p>
          </>}
          <Link to={`/crm?lead=${selected.id}`} className="inline-flex gap-2 items-center bg-primary text-primary-foreground rounded-lg px-4 py-3 text-sm font-semibold">Open CRM & record next step<ArrowRight size={16} /></Link>
          <SalesTools key={selected.id} leadId={selected.id} consent={consent} />
        </>}
      </section>
    </div>
  </div>;
}
