import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import api from '../../lib/axios';
import { apiError } from '../../lib/discovery';

export default function SaveReviewButton({ kind, title, body, leadId, knowledgeIds, knowledgeVersions, providedContext }: { kind: string; title: string; body: string; leadId?: string; knowledgeIds?: string[]; knowledgeVersions?: Record<string,number>; providedContext?: string }) {
  const client = useQueryClient();
  const save = useMutation({ mutationFn: async () => (await api.post('/api/reviews', { kind, title: title.slice(0, 180), body, leadId: leadId || null, knowledgeIds, knowledgeVersions, providedContext })).data,
    onSuccess: () => client.invalidateQueries({ queryKey: ['reviews'] }) });
  return <div className="space-y-2"><button disabled={!body.trim() || body.length > 16000 || save.isPending || save.isSuccess} onClick={() => save.mutate()} className="rounded-lg border border-primary px-4 py-2 text-sm font-semibold text-primary disabled:opacity-50">{save.isPending ? 'Saving…' : save.isSuccess ? 'Saved for review' : 'Save to review queue'}</button>{save.data && <Link className="ml-3 text-sm text-primary underline" to={`/reviews?draft=${save.data.draft.id}`}>Open saved draft</Link>}{save.isError && <p role="alert" className="text-sm text-destructive">{apiError(save.error)}</p>}</div>;
}
