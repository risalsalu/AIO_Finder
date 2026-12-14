import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import api from '../../lib/axios';
import { apiError } from '../../lib/discovery';

export default function OfficialContactCheck({ leadId, website, city }: { leadId: string; website?: string; city?: string }) {
  const [url, setUrl] = useState(website && /^https?:\/\//i.test(website) ? website : '');
  const [confirmed, setConfirmed] = useState(false);
  const client = useQueryClient();
  const check = useMutation<{ reviewId: string; result: { state: string; phones: string[]; evidence: { sourceUrl: string; excerpt: string }[] } }>({
    mutationFn: async () => (await api.post(`/api/lead/${leadId}/check-official-website`, { website: url.trim(), confirmOfficialWebsite: confirmed })).data,
    onSuccess: () => { for (const key of ['reviews', 'leads', 'lead-details']) client.invalidateQueries({ queryKey: [key] }); },
  });
  return <section className="rounded-xl border border-primary/30 bg-primary/5 p-4 space-y-3">
    <h3 className="font-semibold">Agent official website check</h3>
    <p className="text-xs text-muted-foreground">The RAG agent's website tool checks the business name, city, published phone links and closure notices. Evidence goes to the review queue. Your saved phone and operating status stay unchanged until you approve and apply a change.</p>
    {!city && <p className="text-xs text-amber-400">Add the business city in Edit Client Info before running this check.</p>}
    <form className="space-y-3" onSubmit={e => { e.preventDefault(); check.mutate(); }}>
      <label className="block text-xs font-semibold">Official business website<input type="url" required value={url} onChange={e => { setUrl(e.target.value); setConfirmed(false); check.reset(); }} placeholder="https://business-website.com" className="mt-1 w-full rounded-lg border border-border bg-background px-3 py-2 text-sm" /></label>
      <label className="flex items-start gap-2 text-xs"><input type="checkbox" checked={confirmed} onChange={e => setConfirmed(e.target.checked)} />I confirm this is the business's own website, not a directory or social profile.</label>
      <button type="submit" disabled={!city || !confirmed || check.isPending} className="rounded-lg bg-primary px-3 py-2 text-xs font-semibold text-primary-foreground disabled:opacity-50">{check.isPending ? 'Checking website…' : 'Check website & send for review'}</button>
    </form>
    {check.isError && <p role="alert" className="text-xs text-destructive">{apiError(check.error)}</p>}
    {check.data && <div role="status" className="space-y-2 text-xs"><p>Result: {check.data.result.state}. No phone or status changed.</p>{!!check.data.result.phones.length && <p>Published phone(s): {check.data.result.phones.join(', ')}</p>}<Link to={`/reviews?draft=${check.data.reviewId}`} className="inline-block font-semibold text-primary underline">Open evidence in review queue</Link></div>}
  </section>;
}
