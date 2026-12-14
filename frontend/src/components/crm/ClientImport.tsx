import { useRef, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import api from '../../lib/axios';
import { apiError } from '../../lib/discovery';

export default function ClientImport() {
  const input = useRef<HTMLInputElement>(null);
  const client = useQueryClient();
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  const [errors, setErrors] = useState<string[]>([]);
  async function template() {
    try {
      const { data } = await api.get('/api/clients/template', { responseType: 'blob' });
      const url = URL.createObjectURL(data);
      const link = document.createElement('a'); link.href = url; link.download = 'client-import-template.xlsx'; link.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (error) { setMessage(apiError(error)); }
  }
  async function upload(file: File) {
    setBusy(true); setMessage(''); setErrors([]);
    try {
      const body = new FormData(); body.append('file', file);
      const { data } = await api.post('/api/clients/import', body, { headers: { 'Content-Type': 'multipart/form-data' } });
      setMessage(data.message);
      for (const key of ['leads', 'workspace', 'prospects', 'dashboard-summary']) await client.invalidateQueries({ queryKey: [key] });
    } catch (error) {
      setMessage(apiError(error));
      setErrors((error as { response?: { data?: { errors?: string[] } } }).response?.data?.errors ?? []);
    } finally { setBusy(false); if (input.current) input.current.value = ''; }
  }
  return <section className="rounded-2xl border border-border bg-card p-4 space-y-3">
    <div className="flex flex-wrap items-center justify-between gap-3">
      <div><h3 className="font-semibold">Import your clients</h3><p className="text-xs text-muted-foreground">Download the Excel template, fill in client details, then upload. Phone or email required. Up to 500 rows; duplicates skipped.</p></div>
      <div className="flex gap-2"><button onClick={template} className="rounded-xl border border-border px-3 py-2 text-sm">Download template</button><button disabled={busy} onClick={() => input.current?.click()} className="rounded-xl bg-primary px-3 py-2 text-sm font-semibold text-primary-foreground disabled:opacity-50">{busy ? 'Importing…' : 'Upload Excel'}</button></div>
      <input ref={input} type="file" accept=".xlsx" className="hidden" aria-label="Upload client Excel template" onChange={e => { const file = e.target.files?.[0]; if (file) void upload(file); }} />
    </div>
    {message && <p role="status" className="text-sm">{message}</p>}
    {errors.length > 0 && <ul role="alert" className="max-h-32 overflow-auto text-sm text-destructive">{errors.map((error, i) => <li key={i}>{error}</li>)}</ul>}
  </section>;
}
