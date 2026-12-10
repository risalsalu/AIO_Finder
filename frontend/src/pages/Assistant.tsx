import { useState } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { Sparkles, BookOpen } from 'lucide-react';
import axios from 'axios';
import api from '../lib/axios';

interface Status { enabled: boolean; configured: boolean; available: boolean; model?: string; dailyRequestLimit: number }
interface Lead { id: string; business: { name: string } }
interface Answer {
  answer: string; recommendations: string[]; outreachDraft?: string;
  sources: { id: string; title: string; excerpt: string }[]; model?: string;
}

export default function Assistant() {
  const [question, setQuestion] = useState('');
  const [leadId, setLeadId] = useState('');
  const [consent, setConsent] = useState(false);
  const status = useQuery<Status>({ queryKey: ['assistant-status'], queryFn: async () => (await api.get('/api/assistant/status')).data, retry: false });
  const leads = useQuery<Lead[]>({ queryKey: ['assistant-leads'], queryFn: async () => (await api.get('/api/lead?pageSize=200')).data });
  const ask = useMutation<Answer, Error>({
    mutationFn: async () => (await api.post('/api/assistant/ask', {
      question: question.trim(), leadId: leadId || null, allowExternalProcessing: consent,
    })).data,
  });
  const ready = status.data?.enabled && status.data.configured && status.data.available;
  const error = axios.isAxiosError(ask.error) ? ask.error.response?.data?.message || 'The AI request could not complete. Try again later.' : ask.error?.message;

  return <div className="max-w-4xl mx-auto space-y-6 min-w-0">
    <header>
      <h1 className="text-2xl font-bold flex items-center gap-2"><Sparkles className="text-primary" />AI Assistant</h1>
      <p className="text-muted-foreground mt-2">Ask about your CRM leads, saved website audits and notes. Answers link back to retrieved evidence.</p>
    </header>
    <section className="bg-card border border-border rounded-2xl p-5 space-y-4">
      <p className="text-sm" role="status">{status.isPending ? 'Checking Gemini connection…' : ready ? `Gemini configured · ${status.data?.model} · up to ${status.data?.dailyRequestLimit} requests/day across this server` : 'Gemini is not available. An administrator must configure the private server key and enable the agent.'}</p>
      <label className="block text-sm font-medium">Knowledge scope
        <select value={leadId} onChange={event => { setLeadId(event.target.value); ask.reset(); }} className="block w-full mt-2 rounded-xl bg-background border border-border p-3">
          <option value="">My accessible CRM leads (most recent 200)</option>
          {leads.data?.map(lead => <option key={lead.id} value={lead.id}>{lead.business.name}</option>)}
        </select>
      </label>
      <form onSubmit={event => { event.preventDefault(); ask.mutate(); }} className="space-y-4">
        <label className="block text-sm font-medium">Your question
          <textarea value={question} onChange={event => setQuestion(event.target.value)} minLength={3} maxLength={1000} required rows={4}
            placeholder="Which leads should I prioritize, and what evidence supports that?"
            className="block w-full mt-2 rounded-xl bg-background border border-border p-3 resize-y" />
        </label>
        <label className="flex items-start gap-3 text-sm text-muted-foreground">
          <input type="checkbox" checked={consent} onChange={event => setConsent(event.target.checked)} className="mt-1" />
          <span>I agree to send this question and up to five retrieved CRM snippets (lead details, notes and saved audit facts) to Google Gemini. Google API usage may incur charges. Passwords and authentication tokens are excluded.</span>
        </label>
        <button type="submit" disabled={!ready || !consent || ask.isPending || question.trim().length < 3}
          className="bg-primary text-primary-foreground font-semibold px-5 py-3 rounded-xl disabled:opacity-50">
          {ask.isPending ? 'Retrieving evidence and asking Gemini…' : 'Ask Gemini'}
        </button>
      </form>
      {error && <p role="alert" className="text-rose-500 text-sm">{error}</p>}
    </section>
    {ask.data && <section className="bg-card border border-border rounded-2xl p-5 space-y-5" aria-live="polite">
      <h2 className="font-bold text-lg">Answer grounded in your CRM</h2>
      <p className="whitespace-pre-wrap break-words">{ask.data.answer}</p>
      {ask.data.recommendations.length > 0 && <div><h3 className="font-semibold mb-2">AI suggestions — review before acting</h3><ul className="list-disc pl-5 space-y-2">{ask.data.recommendations.map((item, index) => <li key={index}>{item}</li>)}</ul></div>}
      {ask.data.outreachDraft && <div><h3 className="font-semibold mb-2">Unsent outreach draft</h3><p className="whitespace-pre-wrap break-words bg-background rounded-xl p-4">{ask.data.outreachDraft}</p></div>}
      <div className="space-y-3"><h3 className="font-semibold flex gap-2 items-center"><BookOpen size={18} />Retrieved sources</h3>
        {ask.data.sources.map(source => <details key={source.id} className="border border-border rounded-xl p-3"><summary className="cursor-pointer font-medium">{source.title}</summary><p className="text-xs text-muted-foreground mt-2 break-all">Source {source.id}</p><p className="text-sm whitespace-pre-wrap break-words mt-2">{source.excerpt}</p></details>)}
      </div>
      <p className="text-xs text-muted-foreground">AI can make mistakes. Audit facts and scores are unchanged. No message has been sent and no CRM record was edited.</p>
    </section>}
  </div>;
}
