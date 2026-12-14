import {
  LayoutDashboard,
  Radar,
  Search,
  Map,
  Layers,
  CalendarClock,
  ShieldCheck,
  ClipboardList, BookOpen, Wrench, BarChart3,
} from 'lucide-react';
import type { LucideIcon } from 'lucide-react';

export interface WorkspaceLink { to: string; label: string; icon: LucideIcon }
export interface WorkspaceSection { label: string; adminOnly?: boolean; links: WorkspaceLink[] }

export const workspaceSections: WorkspaceSection[] = [
  {
    label: 'Start Here',
    links: [
      { to: '/sales', label: 'Sales Desk', icon: LayoutDashboard },
      { to: '/dashboard', label: 'Overview', icon: Layers },
      { to: '/training', label: 'Training guide', icon: BookOpen },
    ],
  },
  {
    label: '1. Find Leads',
    links: [
      { to: '/discovery', label: 'Find Leads', icon: Search },
      { to: '/search', label: 'Map Search', icon: Map },
      { to: '/scheduled-leads', label: 'Daily Leads', icon: Radar },
    ],
  },
  {
    label: '2. Manage & Close',
    links: [
      { to: '/crm', label: 'CRM Pipeline', icon: Layers },
      { to: '/follow-ups', label: 'Follow-ups', icon: CalendarClock },
      { to: '/assistant', label: 'CRM Assistant', icon: Search },
      { to: '/reviews', label: 'Review queue', icon: ClipboardList },
      { to: '/workbench', label: 'AI Workbench', icon: Wrench },
      { to: '/knowledge', label: 'Company knowledge', icon: BookOpen },
      { to: '/insights', label: 'Sales insights', icon: BarChart3 },
    ],
  },
  {
    label: 'Admin',
    adminOnly: true,
    links: [
      { to: '/admin', label: 'Admin Center', icon: ShieldCheck },
    ],
  },
];

const extraTitles: Record<string, string> = {
  '/directory': 'Saved Businesses',
  '/assistant': 'AI Assistant',
};

export const pageTitle = (path: string) =>
  workspaceSections.flatMap(s => s.links).find(l => l.to === path)?.label ??
  extraTitles[path] ??
  'AIO Finder';
