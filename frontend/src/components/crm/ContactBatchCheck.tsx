import { Link } from 'react-router-dom';
import { useId, useState } from 'react';
import { ChevronDown, ChevronUp, X } from 'lucide-react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import api from '../../lib/axios';
import { apiError } from '../../lib/discovery';
interface Item { leadId: string; name: string; state: string; website?: string; message?: string; reviewId?: string; searchSuggestionsHtml?: string; sources?: string[] }
interface Run { runId: string; status: string; providerNotice?: string; startedAt: string; finishedAt?: string; items: Item[] }
export default function ContactBatchCheck() {
  const [hidden, setHidden] = useState(false);
  const [expanded, setExpanded] = useState(false);
  const detailsId = useId();
  const client = useQueryClient();
  const status = useQuery<{ run: Run | null }>({ queryKey: ['contact-batch'], queryFn: async () => (await api.get('/api/contact-batches')).data,
    refetchInterval: q => ['Queued','Running'].includes(q.state.data?.run?.status || '') ? 3000 : false });
  const start = useMutation({ mutationFn: async () => (await api.post('/api/contact-batches')).data,
    onSuccess: data => { setExpanded(true); client.setQueryData(['contact-batch'], data); client.invalidateQueries({ queryKey: ['reviews'] }); } });
  const run = status.data?.run;
  const busy = ['Queued','Running'].includes(run?.status || '');
  const done = run?.items.filter(i => !['Queued','Checking'].includes(i.state)).length ?? 0;
  const reviews = run?.items.filter(i => i.reviewId).length ?? 0;
  if (hidden) return <button type="button" onClick={() => { setHidden(false); setExpanded(false); }} className="inline-flex items-center gap-2 rounded-xl border border-border px-4 py-2 text-sm font-semibold"><ChevronDown className="h-4 w-4" /> Show CRM contact checks{busy ? ' · Running' : ''}</button>;
  return <section aria-label="Automatic CRM contact checks" className="rounded-2xl border border-primary/30 bg-card p-4 space-y-3">
    <div className="flex justify-end gap-2">
      <button type="button" aria-expanded={expanded} aria-controls={detailsId} onClick={() => setExpanded(value => !value)} className="inline-flex items-center gap-1 rounded-lg border border-border px-3 py-1.5 text-xs font-semibold">{expanded ? <ChevronUp className="h-4 w-4" /> : <ChevronDown className="h-4 w-4" />}{expanded ? 'Hide results' : 'Show results'}</button>
      <button type="button" aria-label="Close CRM contact checks" title="Close panel" onClick={() => setHidden(true)} className="rounded-lg border border-border p-1.5 hover:bg-secondary"><X className="h-4 w-4" /></button>
    </div>
    <div className="flex flex-wrap items-center justify-between gap-3"><div><h3 className="font-semibold">Automatic CRM contact checks</h3><p className="mt-1 max-w-3xl text-xs text-muted-foreground">The agent finds official websites, checks business identity and published phone numbers, and flags closure evidence. Website discovery uses Tavily free search. No URLs to enter. Proposed changes go to review; saved phones and operating status stay unchanged.</p></div><button type="button" onClick={() => start.mutate()} disabled={busy || start.isPending} className="rounded-xl bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground disabled:opacity-50">{busy ? 'Checking CRM leads…' : start.isPending ? 'Starting…' : 'Check all CRM leads'}</button></div>
    {(start.isError || status.isError) && <p role="alert" className="text-sm text-destructive">{apiError(start.error || status.error)}</p>}
    {!run && expanded && <p id={detailsId} className="text-sm text-muted-foreground">{status.isLoading ? 'Loading contact checks…' : 'No results yet. Use Check all CRM leads to start.'}</p>}
    {run && <><div role="status" className="flex flex-wrap gap-4 text-sm"><span>{run.status}</span><strong>{done} / {run.items.length} processed</strong><span>{reviews} sent for review</span><span>{run.items.filter(i => i.state === 'WebsiteMatched').length} official phone matches</span><span>{run.items.filter(i => i.state === 'Conflict' || i.state === 'ConflictNeedsVerification').length} phone conflicts</span><span>{run.items.filter(i => i.state === 'ProviderUnavailable' || i.state === 'Unavailable').length} search unavailable</span><span>{run.items.filter(i => i.state === 'NeedsIdentity').length} need business identity</span></div>
      {run.providerNotice && <p role="alert" className="rounded-lg border border-amber-500/30 bg-amber-500/10 p-3 text-sm text-amber-400">{run.providerNotice} Unavailable searches are not verified results. Retry after the search limit resets or configure a free Tavily key, then rerun this batch.</p>}
      <div id={detailsId} hidden={!expanded}><div className="grid gap-2 md:grid-cols-2 xl:grid-cols-3">{expanded && run.items.map(item => <div key={item.leadId} className="min-w-0 rounded-lg border border-border p-3 text-xs space-y-2"><div className="flex justify-between gap-2"><strong>{item.name}</strong><span className={item.reviewId ? 'text-primary' : 'text-muted-foreground'}>{item.state}</span></div>{item.website && <p className="break-all text-muted-foreground">{item.website}</p>}{item.message && <p className="text-muted-foreground">{item.message}</p>}{item.reviewId && <Link className="inline-block text-primary underline" to={`/reviews?draft=${item.reviewId}`}>Review evidence</Link>}{item.searchSuggestionsHtml && <details><summary>Search suggestions and sources</summary><iframe title={`Search sources for ${item.name}`} sandbox="allow-popups allow-popups-to-escape-sandbox" className="mt-2 h-40 w-full border-0" srcDoc={`<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; img-src https:; base-uri 'none'; form-action 'none'">${item.searchSuggestionsHtml}`} /></details>}</div>)}</div></div>
    </>}
  </section>;
}
