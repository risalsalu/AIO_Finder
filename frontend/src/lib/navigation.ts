import { LayoutDashboard, Search, Layers, CalendarClock, ClipboardList, Settings } from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
export interface WorkspaceLink { to: string; label: string; icon: LucideIcon }
export interface WorkspaceSection { label: string; adminOnly?: boolean; links: WorkspaceLink[] }
export const workspaceSections: WorkspaceSection[] = [
  { label: 'Workspace', links: [
    { to: '/sales', label: 'Dashboard', icon: LayoutDashboard },
    { to: '/discovery', label: 'Find Leads', icon: Search },
    { to: '/crm', label: 'Clients', icon: Layers },
    { to: '/follow-ups', label: 'Follow-ups', icon: CalendarClock },
    { to: '/reviews', label: 'Review', icon: ClipboardList },
  ] },
  { label: 'Preferences & tools', links: [{ to: '/settings', label: 'Settings', icon: Settings }] },
];
const dashboardPaths = ['/sales', '/dashboard'];
const discoveryPaths = ['/discovery', '/search', '/scheduled-leads', '/directory'];
const settingsPaths = ['/settings', '/training', '/knowledge', '/assistant', '/workbench', '/insights', '/admin'];
export const workspaceActive = (to: string, path: string) =>
  to === '/sales' ? dashboardPaths.includes(path) : to === '/discovery' ? discoveryPaths.includes(path) :
  to === '/settings' ? settingsPaths.includes(path) : to === path;
export const contextualLinks = (path: string) => dashboardPaths.includes(path) ? [
  { to: '/sales', label: 'Today' }, { to: '/dashboard', label: 'Overview' },
] : discoveryPaths.includes(path) ? [
  { to: '/discovery', label: 'Search' }, { to: '/search', label: 'Map' },
  { to: '/scheduled-leads', label: 'Daily leads' }, { to: '/directory', label: 'Saved businesses' },
] : [];
const titles: Record<string, string> = {
  '/dashboard': 'Overview', '/search': 'Map search', '/scheduled-leads': 'Daily leads', '/directory': 'Saved businesses',
  '/training': 'Training guide', '/knowledge': 'Company knowledge', '/assistant': 'CRM assistant',
  '/workbench': 'AI workbench', '/insights': 'Sales insights', '/admin': 'Administration',
};
export const pageTitle = (path: string) => workspaceSections.flatMap(s => s.links).find(l => l.to === path)?.label ?? titles[path] ?? 'AIO Finder';
