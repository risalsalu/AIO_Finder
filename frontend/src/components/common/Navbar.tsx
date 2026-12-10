import React from 'react';
import { Link, useLocation } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { Bell, Building2 } from 'lucide-react';
import api from '../../lib/axios';
import { useAuth } from '../../context/AuthContext';
import { COMPANY_META } from '../../lib/companies';
import { pageTitle } from '../../lib/navigation';

interface DueSummary {
  total: number;
}

const Navbar: React.FC = () => {
  const location = useLocation();
  const { activeCompany } = useAuth();
  const dueQuery = useQuery<DueSummary>({
    queryKey: ['workspace', 'due-reminders', activeCompany],
    queryFn: async () =>
      (await api.get('/api/workspace/accounts', {
        params: { view: 'followups', dueOnly: true, page: 1, pageSize: 1 },
      })).data,
    refetchInterval: 60_000,
  });

  const dueCount = dueQuery.data?.total ?? 0;

  return (
    <header className="h-16 shrink-0 border-b border-border bg-card/80 backdrop-blur-sm flex items-center justify-between px-4 md:px-8 sticky top-0 z-40">
      <div className="flex items-center space-x-3">
        <h1 className="text-xl font-bold tracking-tight text-foreground font-sans">
          {pageTitle(location.pathname)}
        </h1>
      </div>

      <div className="flex items-center space-x-3">
        {activeCompany && (
          <span className="hidden sm:inline-flex items-center gap-1.5 text-xs font-semibold border border-border bg-secondary/70 text-foreground px-3 py-1 rounded-full">
            <Building2 className="h-3.5 w-3.5 text-primary" />
            <span>{COMPANY_META[activeCompany].name}</span>
          </span>
        )}
        <Link
          to="/follow-ups"
          aria-label={dueCount > 0 ? `${dueCount} due follow-up reminders` : 'Follow-up reminders'}
          className={`inline-flex items-center gap-1.5 rounded-full border px-3 py-1 text-xs font-semibold transition-colors ${
            dueCount > 0
              ? 'border-amber-500/40 bg-amber-500/15 text-amber-700 dark:text-amber-300 hover:bg-amber-500/25'
              : 'border-border bg-secondary/60 text-muted-foreground hover:text-foreground'
          }`}
        >
          <Bell className="h-3.5 w-3.5" />
          <span>{dueCount > 0 ? `${dueCount} due` : 'Follow-ups'}</span>
        </Link>
      </div>
    </header>
  );
};

export default Navbar;
