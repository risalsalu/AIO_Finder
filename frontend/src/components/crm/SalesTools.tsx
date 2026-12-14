import { useState } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { Copy, Download, RefreshCw } from 'lucide-react';
import api from '../../lib/axios';
import { apiError } from '../../lib/discovery';
import { proposalHtml } from '../../lib/proposals';
import SaveReviewButton from './SaveReviewButton';

interface Evidence { id: string; title: string; text: string }
interface Ai { summary: string; nextAction: string; message?: string; citations: string[]; model?: string }
interface Draft { leadId: string; companyName: string; businessName: string; title: string; body: string; nextAction: string; sources: Evidence[]; reviewRequired: boolean; outreachSent: boolean; crmChanged: boolean }
interface Result { draft?: Draft; ai?: Ai; sources?: Evidence[]; warning?: string }
export interface Candidate { id: string; name: string; category?: string; city?: string; stage: string; priority: number; reasons: string[]; nextAction: string; evidence: Evidence }
interface Shortlist { generatedAt: string; items: Candidate[]; evaluated: number; totalEligibleBeforeExclusions: number; note: string }
const field = 'w-full border border-border rounded-lg bg-background px-3 py-2 text-sm';
const button = 'rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground disabled:opacity-50';
const services = ['Website Development', 'Website Redesign & SSL/Mobile Fix', 'WhatsApp Automation', 'Restaurant POS', 'Custom Software', 'Mobile App'];

function Sources({ sources }: { sources: Evidence[] }) {
  return <details className="text-xs border-t border-border pt-3"><summary className="font-semibold cursor-pointer">Saved evidence used</summary>{sources.map(s => <p key={s.id} className="mt-3 whitespace-pre-wrap break-words"><strong>{s.title}</strong><br />{s.text}</p>)}</details>;
}

export function DailyShortlist({ consent, select }: { consent: boolean; select: (lead: Candidate) => void }) {
  const list = useQuery<Shortlist>({ queryKey: ['sales-shortlist'], queryFn: async () => (await api.get('/api/sales/shortlist')).data, refetchInterval: 60_000 });
  const briefing = useMutation<Result>({ mutationFn: async () => (await api.post('/api/sales/shortlist/brief', { allowExternalProcessing: consent })).data });
  return <section className="border border-border bg-card rounded-xl p-5 space-y-4">
    <div className="flex flex-wrap items-center justify-between gap-3"><div><h2 className="font-semibold text-lg">Today's sales shortlist</h2><p className="text-sm text-muted-foreground">Due follow-ups and saved opportunities, with a reason for every suggestion.</p></div><div className="flex gap-2"><button aria-label="Refresh sales shortlist" className="rounded-lg border border-border px-3 py-2" onClick={() => { briefing.reset(); list.refetch(); }}><RefreshCw size={16} /></button><button className={button} disabled={!consent || briefing.isPending || !list.data?.items.length} onClick={() => briefing.mutate()}>{briefing.isPending ? 'Preparing briefing…' : 'AI briefing'}</button></div></div>
    {list.isPending && <p role="status" className="text-sm">Checking your leads…</p>}
    {list.isError && <p role="alert" className="text-sm text-destructive">{apiError(list.error)}</p>}
    {list.data && <><div className="grid gap-3 md:grid-cols-2">{list.data.items.map((lead, index) => <button key={lead.id} onClick={() => select(lead)} className="border border-border rounded-lg p-4 text-left hover:border-primary transition-colors min-w-0"><p className="text-xs text-muted-foreground mb-1">{index + 1}. {lead.stage} · {lead.priority} priority points</p><p className="font-semibold break-words">{lead.name}</p><ul className="mt-2 text-xs text-muted-foreground list-disc pl-4 space-y-1">{lead.reasons.map(r => <li key={r}>{r}</li>)}</ul><p className="mt-3 text-xs text-primary font-medium">{lead.nextAction}</p></button>)}</div>{!list.data.items.length && <p className="text-sm text-muted-foreground">No eligible leads right now. Find businesses or review your scheduled follow-ups.</p>}<p className="text-xs text-muted-foreground">{list.data.note} Evaluated {list.data.evaluated} of {list.data.totalEligibleBeforeExclusions} candidates. Updated {new Date(list.data.generatedAt).toLocaleString()}.</p></>}
    {briefing.isError && <p role="alert" className="text-sm text-destructive">{apiError(briefing.error)}</p>}
    {briefing.data?.ai && <div className="bg-background rounded-lg p-4 space-y-2 text-sm" aria-live="polite"><h3 className="font-semibold">AI briefing · review against the evidence</h3><p className="whitespace-pre-wrap">{briefing.data.ai.summary}</p><p><strong>Suggested next action:</strong> {briefing.data.ai.nextAction}</p><Sources sources={(briefing.data.sources ?? []).filter(s => briefing.data!.ai!.citations.includes(s.id))} /></div>}
  </section>;
}

export default function SalesTools({ leadId, consent }: { leadId: string; consent: boolean }) {
  const [tab, setTab] = useState<'follow-up' | 'proposal'>('follow-up');
  const [scope, setScope] = useState(''); const [service, setService] = useState(services[0]);
  const [amount, setAmount] = useState(''); const [currency, setCurrency] = useState('INR');
  const [timeline, setTimeline] = useState(''); const [terms, setTerms] = useState('');
  const [body, setBody] = useState(''); const [copied, setCopied] = useState(false); const [copyError, setCopyError] = useState('');
  const prepare = useMutation<Result, Error, 'follow-up' | 'proposal'>({
    mutationFn: async kind => (await api.post(`/api/sales/${kind}`, kind === 'follow-up' ? { leadId, allowExternalProcessing: consent } : {
      leadId, service, scope: scope.trim(), amount: amount ? Number(amount) : null, currency, timeline: timeline.trim() || null, terms: terms.trim() || null, allowExternalProcessing: consent,
    })).data,
    onSuccess: result => { setBody(result.draft?.body ?? ''); setCopied(false); setCopyError(''); },
  });
  const switchTab = (value: typeof tab) => { setTab(value); prepare.reset(); setBody(''); setCopied(false); setCopyError(''); };
  const download = () => {
    const draft = prepare.data?.draft; if (!draft) return;
    const url = URL.createObjectURL(new Blob([proposalHtml(draft.companyName, draft.businessName, body)], { type: 'text/html;charset=utf-8' }));
    const link = document.createElement('a'); link.href = url; link.download = `${draft.businessName.replace(/[^a-z0-9-]+/gi, '-').slice(0, 80) || 'business'}-proposal-draft.html`; link.click(); window.setTimeout(() => URL.revokeObjectURL(url), 1000);
  };
  return <section className="border-t border-border pt-5 space-y-4">
    <h3 className="font-semibold">Prepare your next step</h3>
    <div className="flex gap-2" role="group" aria-label="Sales draft type">{(['follow-up', 'proposal'] as const).map(value => <button key={value} disabled={prepare.isPending} aria-pressed={tab === value} onClick={() => switchTab(value)} className={`rounded-lg px-3 py-2 text-sm font-semibold ${tab === value ? 'bg-primary text-primary-foreground' : 'bg-secondary'}`}>{value === 'follow-up' ? 'Personalized follow-up' : 'Proposal'}</button>)}</div>
    <form className="space-y-3" onSubmit={e => { e.preventDefault(); prepare.mutate(tab); }}>
      {tab === 'follow-up' ? <p className="text-sm text-muted-foreground">Use the current stage and saved notes. With AI enabled, receive optional personalized wording alongside the saved-facts draft.</p> : <>
        <label className="block text-sm font-medium">Service<select className={`${field} mt-1`} value={service} onChange={e => setService(e.target.value)}>{services.map(s => <option key={s}>{s}</option>)}</select></label>
        <label className="block text-sm font-medium">Scope for this proposal<textarea className={`${field} mt-1`} required minLength={10} maxLength={2000} rows={4} value={scope} onChange={e => setScope(e.target.value)} placeholder="Enter the deliverables you have reviewed and want to propose." /></label>
        <div className="grid grid-cols-2 gap-3"><label className="text-sm font-medium">Quoted amount (optional)<input className={`${field} mt-1`} type="number" min="0.01" max="1000000000" step="0.01" value={amount} onChange={e => setAmount(e.target.value)} /></label><label className="text-sm font-medium">Currency<select className={`${field} mt-1`} value={currency} onChange={e => setCurrency(e.target.value)}>{['INR','USD','AED','EUR','GBP'].map(c => <option key={c}>{c}</option>)}</select></label></div>
        <label className="block text-sm font-medium">Delivery estimate (optional)<input className={`${field} mt-1`} maxLength={200} value={timeline} onChange={e => setTimeline(e.target.value)} placeholder="Enter only an estimate you are ready to propose" /></label>
        <label className="block text-sm font-medium">Payment and other terms (optional)<textarea className={`${field} mt-1`} rows={3} maxLength={1000} value={terms} onChange={e => setTerms(e.target.value)} /></label>
        <p className="text-xs text-muted-foreground">Scope and commercial terms come only from these entries. Blank pricing or dates remain unagreed. AI can suggest a cover note, not new prices or deliverables.</p>
      </>}
      <button className={button} disabled={prepare.isPending || (tab === 'proposal' && scope.trim().length < 10)}>{prepare.isPending ? 'Preparing draft…' : tab === 'proposal' ? 'Prepare proposal draft' : 'Prepare follow-up draft'}</button>
    </form>
    {prepare.isError && <p className="text-sm text-destructive" role="alert">{apiError(prepare.error)}</p>}
    {prepare.data?.draft && <div className="space-y-3" aria-live="polite">
      <div><p className="text-xs text-primary font-semibold">{prepare.data.draft.companyName} · DRAFT FOR REVIEW</p><h4 className="font-semibold mt-1">{prepare.data.draft.title}</h4></div>
      {prepare.data.warning && <p role="status" className="text-sm text-muted-foreground">{prepare.data.warning} The saved-facts draft is available below.</p>}
      {prepare.data.ai && <div className="bg-background border border-border rounded-lg p-3 text-sm space-y-2"><p className="font-semibold">AI suggestion · check the evidence</p><p className="whitespace-pre-wrap">{prepare.data.ai.summary}</p><p>{prepare.data.ai.nextAction}</p>{prepare.data.ai.message && <><p className="whitespace-pre-wrap border-t border-border pt-2">{prepare.data.ai.message}</p><button className="text-primary font-semibold" onClick={() => { setBody(prepare.data!.ai!.message!); setCopied(false); }}>Use this wording in the editor</button></>}</div>}
      <label className="block text-sm font-medium">Editable {tab === 'proposal' ? 'proposal' : 'message'} draft<textarea rows={tab === 'proposal' ? 18 : 7} className={`${field} mt-2 leading-relaxed`} value={body} onChange={e => { setBody(e.target.value); setCopied(false); }} /></label>
      <div className="flex flex-wrap gap-3"><button className="inline-flex items-center gap-2 text-sm text-primary font-semibold" onClick={async () => { try { await navigator.clipboard.writeText(body); setCopied(true); setCopyError(''); } catch { setCopyError('Copy is unavailable. Select and copy the text from the editor.'); } }}><Copy size={16} />{copied ? 'Copied' : 'Copy draft'}</button>{tab === 'proposal' && <button className="inline-flex items-center gap-2 text-sm text-primary font-semibold" onClick={download}><Download size={16} />Download printable proposal</button>}</div>
      {copyError && <p role="status" className="text-xs">{copyError}</p>}
      <SaveReviewButton key={body} kind={tab === 'proposal' ? 'proposal' : 'message'} title={prepare.data.draft.title} body={body} leadId={leadId} />
      <p className="text-xs text-muted-foreground">Nothing was sent or changed in CRM. Save to the review queue to keep this version for later, or copy/download it. Unsaved edits stay on this page only. Review every claim, price and commitment before use.</p>
      <Sources sources={prepare.data.draft.sources} />
    </div>}
  </section>;
}
