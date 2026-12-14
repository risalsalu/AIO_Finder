import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import api from '../../lib/axios';
import { apiError, type RankedListing } from '../../lib/discovery';
import { safeHttpUrl } from '../../lib/html';

export interface Qualification {
  status: string;
  checkedAt: string;
  businessVerified: boolean;
  contactVerified: boolean;
  buyingInterest: string;
  checks: { step: string; state: string; detail: string }[];
  sources: string[];
}

export function QualificationChecks({ proof }: { proof: Qualification }) {
  return <details className="rounded-xl border border-border p-3 text-sm">
    <summary className="cursor-pointer font-medium">{proof.status === 'Shortlisted' ? 'Data verified · buying interest unconfirmed' : 'Verification checks'}</summary>
    <ol className="mt-3 space-y-3">
      {proof.checks.map((check, i) => <li key={`${check.step}-${i}`}>
        <p className="font-medium">{check.step} · {check.state}</p>
        <p className="text-muted-foreground">{check.detail}</p>
      </li>)}
    </ol>
    <div className="mt-3 flex flex-wrap gap-3">
      {proof.sources.map((source, i) => {
        const href = safeHttpUrl(source);
        return href ? <a key={source} href={href} target="_blank" rel="noopener noreferrer" className="text-primary underline">Evidence {i + 1}</a> : null;
      })}
    </div>
    <p className="mt-2 text-xs text-muted-foreground">Checked {new Date(proof.checkedAt).toLocaleString()}</p>
  </details>;
}

interface ReviewResponse {
  total: number;
  excluded: number;
  batch?: { status: string; total: number; completed: number };
  items: { business: RankedListing['business']; qualification?: Qualification; status: string }[];
}

export default function DailyVerification({ admin }: { admin: boolean }) {
  const [page, setPage] = useState(1);
  const client = useQueryClient();
  const query = useQuery<ReviewResponse>({
    queryKey: ['daily-verification', page],
    queryFn: async () => (await api.get('/api/scheduled-leads/review', { params: { page, pageSize: 20 } })).data,
    refetchInterval: q => q.state.data?.batch?.status === 'Running' ? 3000 : false,
  });
  const status = query.data?.batch?.status;
  const completed = query.data?.batch?.completed;
  useEffect(() => {
    if (status === 'Completed') void client.invalidateQueries({ queryKey: ['scheduled-leads'] });
  }, [status, completed, client]);
  const verify = useMutation({
    mutationFn: async () => (await api.post('/api/scheduled-leads/verify')).data,
    onSuccess: () => {
      setTimeout(() => { void client.invalidateQueries({ queryKey: ['daily-verification'] }); }, 2000);
    },
  });
  return <section aria-label="Daily lead verification" className="space-y-4 rounded-2xl border border-border bg-card p-5">
    <div className="flex flex-wrap items-start justify-between gap-3">
      <div>
        <h3 className="font-bold">Verification review · {query.data?.total ?? 0} unresolved</h3>
        <p className="text-sm text-muted-foreground">These businesses stay out of the daily shortlist until identity, website and contact checks pass.</p>
      </div>
      <div className="flex flex-wrap gap-2">
        <button type="button" className="rounded-xl border border-border px-3 py-2 text-sm" onClick={() => void query.refetch()}>Refresh checks</button>
        {admin && <button type="button" disabled={verify.isPending || status === 'Running'}
          className="rounded-xl bg-primary px-3 py-2 text-sm text-primary-foreground disabled:opacity-50"
          onClick={() => verify.mutate()}>{verify.isPending ? 'Queueing…' : 'Recheck current candidates'}</button>}
      </div>
    </div>
    {query.data?.batch && <p role="status" className="text-sm text-muted-foreground">Checks {query.data.batch.status.toLowerCase()} · {query.data.batch.completed}/{query.data.batch.total}</p>}
    {verify.isSuccess && <p role="status" className="text-sm">Verification queued. Contacts and websites are checked without changing saved CRM facts.</p>}
    {(query.isError || verify.isError) && <p role="alert">{apiError(query.error ?? verify.error)}</p>}
    <details>
      <summary className="cursor-pointer text-sm font-medium">Review unresolved businesses</summary>
      <div className="mt-3 grid gap-3 lg:grid-cols-2">
        {query.data?.items.map(item => <article key={item.business.id} className="space-y-2 rounded-xl border border-border p-4">
          <h4 className="font-semibold">{item.business.name}</h4>
          <p className="text-sm text-muted-foreground">{[item.business.category, item.business.city].filter(Boolean).join(' · ')}</p>
          {item.qualification ? <QualificationChecks proof={item.qualification} /> : <p className="text-sm">Verification pending or expired. Not available for daily lead import.</p>}
        </article>)}
      </div>
      {(query.data?.total ?? 0) > 20 && <div className="mt-3 flex gap-3">
        <button type="button" disabled={page <= 1} onClick={() => setPage(p => p - 1)}>Previous</button>
        <span>Page {page}</span>
        <button type="button" disabled={page * 20 >= (query.data?.total ?? 0)} onClick={() => setPage(p => p + 1)}>Next</button>
      </div>}
    </details>
    {!!query.data?.excluded && <p className="text-xs text-muted-foreground">{query.data.excluded} checked businesses excluded because they did not meet the website opportunity requirements.</p>}
  </section>;
}
