import React from 'react';
import { Link, useLocation } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { Bell } from 'lucide-react';
import api from '../../lib/axios';
import { pageTitle } from '../../lib/navigation';

interface DueSummary {
  total: number;
}

const Navbar: React.FC = () => {
  const location = useLocation();
  const dueQuery = useQuery<DueSummary>({
    queryKey: ['workspace', 'due-reminders'],
    queryFn: async () =>
      (await api.get('/api/workspace/accounts', {
        params: { view: 'followups', dueOnly: true, page: 1, pageSize: 1 },
      })).data,
    refetchInterval: 60_000,
  });

  const dueCount = dueQuery.data?.total ?? 0;

  return (
    <header className="h-16 shrink-0 border-b border-border bg-card/50 backdrop-blur-md flex items-center justify-between px-4 md:px-8 sticky top-0 z-40">
      <div className="flex items-center space-x-3">
        <h1 className="text-xl font-bold tracking-tight text-foreground font-sans">
          {pageTitle(location.pathname)}
        </h1>
      </div>

      <div className="flex items-center space-x-3">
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
        <span className="hidden sm:inline-flex text-xs font-semibold bg-primary/10 border border-primary/20 text-primary px-3 py-1 rounded-full">
          Internal CRM
        </span>
      </div>
    </header>
  );
};

export default Navbar;
