import { Link } from 'react-router-dom';
import { BookOpen, Wrench, Search, BarChart3, ShieldCheck, ChevronRight } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
export default function Settings() {
  const { user, theme, toggleTheme } = useAuth();
  const tools = [
    { to: '/training', label: 'Training guide', hint: 'Help with daily tasks', icon: BookOpen },
    { to: '/knowledge', label: 'Company knowledge', hint: 'Services, pricing and approved facts', icon: BookOpen },
    { to: '/assistant', label: 'CRM assistant', hint: 'Ask about your saved business data', icon: Search },
    { to: '/workbench', label: 'AI workbench', hint: 'Prepare and translate drafts', icon: Wrench },
    { to: '/insights', label: 'Sales insights', hint: 'Explore recorded sales activity', icon: BarChart3 },
    ...(user?.role === 'Admin' ? [{ to: '/admin', label: 'Administration', hint: 'Team access and system health', icon: ShieldCheck }] : []),
  ];
  return <div className="max-w-4xl mx-auto space-y-6">
    <header><h2 className="text-2xl font-semibold">Settings & tools</h2><p className="mt-2 text-muted-foreground">Keep daily work in the main menu. Find preferences, help and advanced tools here.</p></header>
    <section className="rounded-2xl border border-border bg-card p-5 flex flex-wrap items-center justify-between gap-4"><div><h3 className="font-semibold">Appearance</h3><p className="text-sm text-muted-foreground">Currently using {theme} mode</p></div><button onClick={toggleTheme} className="rounded-lg border border-border px-4 py-2 text-sm">Switch to {theme === 'dark' ? 'light' : 'dark'} mode</button></section>
    <section><h3 className="font-semibold mb-3">Workspace tools</h3><div className="grid gap-3 sm:grid-cols-2">{tools.map(tool => <Link key={tool.to} to={tool.to} className="rounded-xl border border-border bg-card p-4 flex items-center gap-3 hover:border-primary/50"><tool.icon size={20} className="text-primary shrink-0" /><div className="flex-1"><p className="font-semibold">{tool.label}</p><p className="text-sm text-muted-foreground mt-1">{tool.hint}</p></div><ChevronRight size={16} className="shrink-0" /></Link>)}</div></section>
  </div>;
}
