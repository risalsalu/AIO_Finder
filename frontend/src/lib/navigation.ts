import { LayoutDashboard, Target, Layers, CalendarClock, Users, Search, Map, Database, History, Activity, BarChart3, Download, BookOpen, Sparkles, ShieldCheck, Server, Radar } from 'lucide-react';
import type { LucideIcon } from 'lucide-react';

export interface WorkspaceLink { to: string; label: string; icon: LucideIcon }
export interface WorkspaceSection { label: string; adminOnly?: boolean; links: WorkspaceLink[] }
export const workspaceSections: WorkspaceSection[] = [
  { label: 'Sales', links: [
    { to: '/dashboard', label: 'Dashboard', icon: LayoutDashboard },
    { to: '/prospects', label: 'Best Prospects', icon: Target },
    { to: '/crm', label: 'CRM Pipeline', icon: Layers },
    { to: '/follow-ups', label: 'Follow-ups', icon: CalendarClock },
    { to: '/clients', label: 'Client Accounts', icon: Users },
  ] },
  { label: 'Discovery', links: [
    { to: '/scheduled-leads', label: 'Daily Potential Leads', icon: Radar },
    { to: '/discovery', label: 'Service Discovery', icon: Search },
    { to: '/directory', label: 'Business Library', icon: Database },
    { to: '/search', label: 'Map Search', icon: Map },
    { to: '/search-runs', label: 'My Search Runs', icon: History },
  ] },
  { label: 'Insights & tools', links: [
    { to: '/activity', label: 'Account Activity', icon: Activity },
    { to: '/reports', label: 'Sales Reports', icon: BarChart3 },
    { to: '/exports', label: 'Export Center', icon: Download },
    { to: '/services', label: 'Service Playbook', icon: BookOpen },
    { to: '/assistant', label: 'AI Assistant', icon: Sparkles },
  ] },
  { label: 'Administration', adminOnly: true, links: [
    { to: '/team', label: 'Team Users', icon: Users },
    { to: '/data-quality', label: 'Data Quality', icon: ShieldCheck },
    { to: '/operations', label: 'Jobs & Health', icon: Server },
    { to: '/admin', label: 'Admin Center', icon: ShieldCheck },
  ] },
];
export const pageTitle = (path: string) => workspaceSections.flatMap(s => s.links).find(l => l.to === path)?.label ?? 'AIO Finder';
