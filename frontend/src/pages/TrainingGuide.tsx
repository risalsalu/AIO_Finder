import { useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { BookOpen, Download, ExternalLink, Search, ZoomIn, X } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { COMPANY_META } from '../lib/companies';
import content from '../content/training-guide.json';

interface Module {
  name: string; url: string; body: string; keys: string[]; steps: string[];
  samples: { neoriz: string; emblingo: string };
}
interface Shot { company: string; key: string; title: string; file: string; note: string }
interface Scenario {
  company: string; name: string; category: string; city: string; stage: string;
  notes: string; recommendedService: string;
}
interface Guide {
  modules: Module[]; captures: Shot[]; scenarios: Scenario[];
  tasks: { task: string; input: string; expected: string }[];
}
const guide: Guide = content;
const panel = 'rounded-xl border border-border bg-card p-5 md:p-6 min-w-0';
const asset = (file: string) => '/training-assets/screenshots/' + file;

export default function TrainingGuide() {
  const { activeCompany, user } = useAuth();
  const company = activeCompany ?? 'neoriz';
  const name = COMPANY_META[company].name;
  const [search, setSearch] = useState('');
  const [selected, setSelected] = useState('Sales Desk');
  const [zoom, setZoom] = useState<Shot | null>(null);
  const dialog = useRef<HTMLDialogElement>(null);
  const query = search.trim().toLowerCase();
  const modules = guide.modules.filter(m => !query || (m.name + ' ' + m.steps.join(' ')).toLowerCase().includes(query));
  const current = modules.find(m => m.name === selected) ?? modules[0];
  const screenshots = current?.keys.map(key => guide.captures.find(s => s.company === company && s.key === key)).filter((s): s is Shot => !!s) ?? [];
  const scenarios = guide.scenarios.filter(s => s.company === name);
  const currentIndex = guide.modules.findIndex(m => m.name === current?.name);
  const openImage = (shot: Shot) => { setZoom(shot); dialog.current?.showModal(); };

  return <div className="mx-auto max-w-7xl space-y-6 [overflow-wrap:anywhere]">
    <header className="space-y-3">
      <p className="text-xs font-semibold uppercase tracking-widest text-primary">{name} / Team learning</p>
      <h1 className="flex items-center gap-3 text-3xl font-semibold tracking-tight"><BookOpen className="shrink-0" />Training guide</h1>
      <p className="max-w-3xl text-muted-foreground">Learn every module with screenshots, numbered steps and practical examples for your company. Start with Sales Desk, then follow the conversation through review and CRM.</p>
      <p className="text-xs text-muted-foreground">Screenshot reference: 14 December 2026 · 49 captures across both companies · Example screens may differ from your current records.</p>
    </header>

    <section className="rounded-xl border border-primary/25 bg-primary/5 p-5 space-y-3" aria-label="Training examples notice">
      <p className="text-sm"><strong>All screenshot records are fictional test data.</strong> They were captured in a disposable database. Prices, audits, run counts and agreements shown are examples, not approved company facts. Reading this guide does not change CRM or send messages.</p>
      <p className="text-sm text-muted-foreground">Your workspace selects the company examples automatically. Main administrators can use Switch company to learn the other workspace. Optional Gemini was disabled in these captures; Workbench shows saved-facts checklist mode.</p>
    </section>

    <details className={panel}>
      <summary className="cursor-pointer font-semibold">Your daily sales routine</summary>
      <ol className="mt-4 list-decimal space-y-2 pl-5 text-sm">
        <li>Confirm the company badge and approved company knowledge.</li>
        <li>Open Sales Desk. Inspect due follow-ups and the reasons behind each shortlisted lead.</li>
        <li>Read saved facts. Match the service to a detected gap or ask a qualifying question.</li>
        <li>Prepare a message or proposal. Enter reviewed commercial terms yourself and save the draft to review.</li>
        <li>Review and approve the wording. Send messages manually.</li>
        <li>After the actual conversation, propose accurate CRM notes, stage and reminder in Workbench. Review, approve, then explicitly Apply.</li>
      </ol>
      <p className="mt-4 text-sm text-muted-foreground">Daily Leads shows captured discovery results. Today's sales shortlist in Sales Desk prioritizes existing CRM leads. Priority points are not purchase probabilities.</p>
    </details>

    <div className="grid items-start gap-5 lg:grid-cols-[260px_minmax(0,1fr)]">
      <section className={panel} aria-label="Training modules">
        <label className="block text-sm font-medium" htmlFor="training-search">Find a module or action</label>
        <div className="relative mt-2"><Search size={16} className="absolute left-3 top-3 text-muted-foreground" /><input id="training-search" value={search} onChange={e => setSearch(e.target.value)} placeholder="Proposal, review, leads…" className="w-full rounded-lg border border-border bg-background py-2 pl-9 pr-3 text-sm" /></div>
        <p className="my-3 text-xs text-muted-foreground">{modules.length} of {guide.modules.length} learning sections</p>
        <nav className="flex max-h-72 flex-col gap-1 overflow-y-auto lg:max-h-[65vh]" aria-label="Learning sections">
          {modules.map(m => <button key={m.name} type="button" aria-current={current?.name === m.name ? 'page' : undefined} onClick={() => setSelected(m.name)} className={'min-h-10 rounded-lg px-3 py-2 text-left text-sm ' + (current?.name === m.name ? 'bg-primary text-primary-foreground font-semibold' : 'hover:bg-secondary text-muted-foreground')}>{m.name}</button>)}
        </nav>
        {!modules.length && <p role="status" className="text-sm text-muted-foreground">No matching modules. Try another search.</p>}
      </section>

      {current && <article className={panel} aria-label="Selected module guide">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div><p className="text-xs font-semibold uppercase tracking-widest text-primary">{name}</p><h2 className="mt-2 text-2xl font-semibold">{current.name}</h2></div>
          {current.name === 'Admin Center' && user?.role !== 'Admin' ? <span className="text-xs text-muted-foreground">Live module requires administrator access</span> : <Link to={new URL(current.url).pathname} className="inline-flex min-h-10 items-center gap-2 rounded-lg border border-border px-3 py-2 text-sm font-semibold text-primary">Open module<ExternalLink size={14} /></Link>}
        </div>
        <p className="mt-4 text-sm text-muted-foreground">{current.body.split('**Exercise:**')[0].trim()}</p>
        <ol className="mt-5 list-decimal space-y-3 pl-5 text-sm">{current.steps.map(step => <li key={step}>{step}</li>)}</ol>
        <p className="mt-5 rounded-lg border border-border bg-background p-4 text-sm"><strong>Try this example:</strong> {current.samples[company]}</p>
        <p className="mt-3 text-xs text-muted-foreground">Open module takes you to the live workspace. The TEST records below were never imported into production.</p>
        <div className="mt-6 space-y-6">
          {screenshots.map(shot => <figure key={shot.file}>
            <button type="button" onClick={() => openImage(shot)} className="group block w-full overflow-hidden rounded-lg border border-border bg-background text-left" aria-label={'Enlarge screenshot: ' + shot.title}>
              <img src={asset(shot.file)} alt={name + ' — ' + shot.title} width={1440} height={1100} loading="lazy" className="h-auto w-full" />
              <span className="flex items-center gap-2 border-t border-border p-3 text-xs font-semibold text-primary"><ZoomIn size={14} />Enlarge screenshot</span>
            </button>
            <figcaption className="mt-2 text-xs text-muted-foreground"><strong>{shot.title}.</strong> {shot.note}</figcaption>
          </figure>)}
        </div>
        {current.name === 'Review queue' && <p className="mt-4 text-xs text-muted-foreground">The Applied screenshot also shows a changed-record banner because applying updated the linked lead. Applied status and the Contacted stage confirm completion; do not apply again.</p>}
        <div className="mt-6 flex justify-between gap-3 border-t border-border pt-4">
          <button type="button" disabled={currentIndex <= 0} onClick={() => { setSearch(''); setSelected(guide.modules[currentIndex - 1].name); }} className="min-h-10 text-sm font-semibold text-primary disabled:opacity-40">Previous module</button>
          <button type="button" disabled={currentIndex >= guide.modules.length - 1} onClick={() => { setSearch(''); setSelected(guide.modules[currentIndex + 1].name); }} className="min-h-10 text-sm font-semibold text-primary disabled:opacity-40">Next module</button>
        </div>
      </article>}
    </div>

    <details className={panel}>
      <summary className="cursor-pointer font-semibold">Sign-in screen reference</summary>
      <p className="mt-4 text-sm text-muted-foreground">Use your own team account. The screenshot is from the disposable demo; its credentials are not production credentials.</p>
      <button type="button" onClick={() => openImage(guide.captures.find(s => s.company === 'shared' && s.key === 'login')!)} aria-label="Enlarge sign-in screenshot" className="mt-4 block w-full overflow-hidden rounded-lg border border-border">
        <img src={asset('shared-login.png')} alt="AIO Finder sign-in screen with test credentials omitted" width={1440} height={1100} loading="lazy" className="h-auto w-full" />
      </button>
    </details>

    <details className={panel}>
      <summary className="cursor-pointer font-semibold">All 14 AI Workbench tasks — example inputs</summary>
      <p className="mt-4 text-sm text-muted-foreground">Choose a tool, select the relevant lead, and paste only actual facts. Without optional Gemini, the result is a saved-facts checklist. These are practice inputs; all 14 AI outputs were not generated during the screenshot run.</p>
      <div className="mt-4 grid gap-3 md:grid-cols-2">{guide.tasks.map(task => <div key={task.task} className="rounded-lg border border-border p-4 text-sm"><h3 className="font-semibold">{task.task}</h3><p className="mt-2"><strong>Input:</strong> {task.input}</p><p className="mt-2 text-muted-foreground"><strong>Check:</strong> {task.expected}</p></div>)}</div>
    </details>

    <details className={panel}>
      <summary className="cursor-pointer font-semibold">Test data and printable proposal examples</summary>
      <p className="mt-4 text-sm text-muted-foreground">These scenarios describe starting conditions. During the review exercise, the bakery and cafe test leads moved from New to Contacted only after explicit Apply. Other acceptance/layout fixtures also appear in screenshots.</p>
      <div className="mt-4 grid gap-3 md:grid-cols-3">{scenarios.map(s => <div key={s.name} className="rounded-lg border border-border p-4 text-sm"><h3 className="font-semibold">{s.name}</h3><p className="mt-1 text-xs text-muted-foreground">{s.category} · {s.city} · {s.stage}</p><p className="mt-3">{s.notes}</p><p className="mt-3 text-primary">{s.recommendedService}</p></div>)}</div>
      <div className="mt-4 flex flex-wrap gap-4 text-sm font-semibold text-primary">
        <a href="/training-assets/test-data.json" download className="inline-flex min-h-10 items-center gap-2"><Download size={15} />Test scenarios JSON</a>
        <a href="/training-assets/test-data.csv" download className="inline-flex min-h-10 items-center gap-2"><Download size={15} />Test scenarios CSV</a>
        <a href={'/training-assets/' + company + '-test-proposal.html'} download className="inline-flex min-h-10 items-center gap-2"><Download size={15} />{name} test proposal</a>
      </div>
      <p className="mt-3 text-xs text-muted-foreground">CSV/JSON are practice scenarios, not a native bulk-import schema. All commercial terms are fictional. Provider-shaped IDs in discovery screenshots are test stand-ins, not verified real businesses. Listings and admin infrastructure can be shared; CRM, knowledge and review access stay company-scoped.</p>
    </details>

    <dialog ref={dialog} onClose={() => setZoom(null)} onClick={e => { if (e.target === e.currentTarget) dialog.current?.close(); }} aria-labelledby="training-image-title" className="m-auto max-h-[95dvh] w-[96vw] max-w-[1600px] overflow-auto rounded-xl border border-border bg-card p-3 text-foreground backdrop:bg-black/75">
      <div className="sticky top-0 flex items-center justify-between gap-3 rounded-lg bg-card p-3"><h2 id="training-image-title" className="text-sm font-semibold">{zoom?.title}</h2><button type="button" onClick={() => dialog.current?.close()} aria-label="Close enlarged screenshot" className="rounded-lg border border-border p-2"><X size={18} /></button></div>
      {zoom && <img src={asset(zoom.file)} alt={name + ' — ' + zoom.title} className="h-auto w-full" />}
    </dialog>
  </div>;
}
