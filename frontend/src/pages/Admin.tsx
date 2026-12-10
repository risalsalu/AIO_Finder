import React, { useState } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import api from '../lib/axios';
import { 
  ShieldAlert, 
  CheckCircle2, 
  AlertOctagon, 
  Terminal, 
  Users, 
  RefreshCw,
  Server
} from 'lucide-react';

interface UserInfo {
  id: string;
  email: string;
  firstName: string;
  lastName: string;
  role: string;
  createdAt: string;
}

interface HealthData {
  localAgent?: { enabled: boolean; available: boolean; mode?: string };
  database: string;
  redis: string;
  hangfire: string;
  systemTime: string;
}

interface LogData {
  fileName: string;
  lastUpdated: string;
  lines: string[];
}

const Admin: React.FC = () => {
  const queryClient = useQueryClient();
  const [logRefreshKey, setLogRefreshKey] = useState(0);

  // Fetch Users
  const { data: users, isLoading: loadingUsers } = useQuery<UserInfo[]>({
    queryKey: ['admin-users'],
    queryFn: async () => {
      const res = await api.get('/api/admin/users');
      return res.data;
    }
  });

  // Fetch Health
  const { data: health, refetch: refetchHealth } = useQuery<HealthData>({
    queryKey: ['admin-health'],
    queryFn: async () => {
      const res = await api.get('/api/admin/health');
      return res.data;
    }
  });

  // Fetch Logs
  const { data: logs, isLoading: loadingLogs } = useQuery<LogData>({
    queryKey: ['admin-logs', logRefreshKey],
    queryFn: async () => {
      const res = await api.get('/api/admin/logs');
      return res.data;
    }
  });

  // Role Update mutation
  const updateRoleMutation = useMutation({
    mutationFn: async ({ userId, role }: { userId: string; role: string }) => {
      return await api.put(`/api/admin/users/${userId}/role`, JSON.stringify(role), {
        headers: { 'Content-Type': 'application/json' }
      });
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['admin-users'] });
      alert('User role updated successfully.');
    }
  });

  // Trigger Lead Refresh mutation
  const triggerRefreshMutation = useMutation({
    mutationFn: async () => {
      return await api.post('/api/admin/refresh-leads');
    },
    onSuccess: () => {
      alert('Lead refresh job successfully enqueued in Hangfire.');
    },
    onError: () => {
      alert('Failed to enqueue refresh job. Verify database and API connection.');
    }
  });

  const getLogLineColor = (line: string) => {
    if (line.includes('[FTL]') || line.includes('[ERR]') || line.includes('error') || line.includes('Exception')) {
      return 'text-rose-400 bg-rose-500/5 font-semibold';
    }
    if (line.includes('[WRN]') || line.includes('warning')) {
      return 'text-amber-400 bg-amber-500/5';
    }
    return 'text-muted-foreground';
  };

  const handleRefreshAll = () => {
    refetchHealth();
    setLogRefreshKey((prev) => prev + 1);
  };

  return (
    <div className="space-y-8 font-sans">
      {/* Diagnostic Health grid */}
      <div className="grid grid-cols-1 md:grid-cols-3 gap-6">
        <div className="bg-card text-card-foreground border border-border p-6 rounded-2xl shadow-sm flex flex-col justify-between space-y-4">
          <div className="flex items-center justify-between">
            <h3 className="text-sm font-bold uppercase tracking-wider text-muted-foreground">
              Database Connection
            </h3>
            <Server className="h-5 w-5 text-primary" />
          </div>
          <div className="flex items-center space-x-2">
            {health?.database === 'Healthy' ? (
              <>
                <CheckCircle2 className="h-6 w-6 text-emerald-500" />
                <span className="text-lg font-bold text-emerald-500">Database Healthy</span>
              </>
            ) : (
              <>
                <AlertOctagon className="h-6 w-6 text-rose-500" />
                <span className="text-lg font-bold text-rose-500">Offline / Error</span>
              </>
            )}
          </div>
          <p className="text-xs text-muted-foreground">Connected to local active database instance</p>
        </div>

        <div className="bg-card text-card-foreground border border-border p-6 rounded-2xl shadow-sm flex flex-col justify-between space-y-4">
          <div className="flex items-center justify-between">
            <h3 className="text-sm font-bold uppercase tracking-wider text-muted-foreground">
              Redis Cache
            </h3>
            <Server className="h-5 w-5 text-primary" />
          </div>
          <div className="flex items-center space-x-2">
            {health?.redis === 'Healthy' ? (
              <>
                <CheckCircle2 className="h-6 w-6 text-emerald-500" />
                <span className="text-lg font-bold text-emerald-500">Connected</span>
              </>
            ) : (
              <>
                <ShieldAlert className="h-6 w-6 text-amber-500" />
                <span className="text-lg font-bold text-amber-500">Redis Offline</span>
              </>
            )}
          </div>
          <p className="text-xs text-muted-foreground">Graceful fallbacks applied; cache items stored locally</p>
        </div>

        <div className="bg-card text-card-foreground border border-border p-6 rounded-2xl shadow-sm flex flex-col justify-between space-y-4">
          <div className="flex items-center justify-between">
            <h3 className="text-sm font-bold uppercase tracking-wider text-muted-foreground">
              Hangfire Workers
            </h3>
            <Server className="h-5 w-5 text-primary" />
          </div>
          <div className="flex items-center space-x-2">
            <CheckCircle2 className="h-6 w-6 text-emerald-500" />
            <span className="text-lg font-bold text-emerald-500">1 Queue Server Active</span>
          </div>
          <p className="text-xs text-muted-foreground">Listening for website audits and email reminder schedules</p>
        </div>
      </div>

      <div className="bg-card text-card-foreground border border-border p-6 rounded-2xl shadow-sm">
        <h3 className="text-sm font-bold uppercase tracking-wider text-muted-foreground">Local Python Agent</h3>
        <p className="text-lg font-bold mt-2">
          {!health ? 'Checking connection...' : !health.localAgent?.enabled ? 'Disabled' : health.localAgent.available ? 'Connected' : 'Unavailable'}
        </p>
        <p className="text-xs text-muted-foreground mt-2">
          {health?.localAgent?.enabled ? 'Website audits run through the local agent. Failed jobs retry automatically.' : 'Website audits use the built-in analyzer.'}
        </p>
      </div>

      {/* AUTOMATION REFRESH PANEL */}
      <div className="bg-card text-card-foreground border border-border p-6 rounded-2xl shadow-sm flex flex-col md:flex-row md:items-center justify-between gap-4">
        <div>
          <h3 className="text-lg font-bold tracking-tight text-foreground flex items-center space-x-2">
            <RefreshCw className="h-5 w-5 text-primary" />
            <span>Lead Data Refresh Automation</span>
          </h3>
          <p className="text-sm text-muted-foreground mt-1">
            Triggers a Hangfire background job to crawl and refresh website analysis, SEO status, and quality scores for all leads in the CRM.
          </p>
        </div>
        <button
          onClick={() => triggerRefreshMutation.mutate()}
          disabled={triggerRefreshMutation.isPending}
          className="flex items-center space-x-1.5 px-4 py-2.5 bg-primary text-primary-foreground font-bold rounded-xl shadow-lg shadow-primary/20 hover:bg-primary/95 transition-all disabled:opacity-50 cursor-pointer shrink-0"
        >
          <RefreshCw className={`h-4 w-4 ${triggerRefreshMutation.isPending ? 'animate-spin' : ''}`} />
          <span>{triggerRefreshMutation.isPending ? 'Queuing...' : 'Queue Lead Refresh Now'}</span>
        </button>
      </div>

      {/* User Management Section */}
      <div className="bg-card text-card-foreground border border-border p-6 rounded-2xl shadow-sm">
        <h3 className="text-lg font-bold tracking-tight text-foreground flex items-center space-x-2 mb-6">
          <Users className="h-5 w-5 text-primary" />
          <span>User Role Administration</span>
        </h3>

        <div className="overflow-x-auto border border-border rounded-xl">
          <table className="w-full text-left border-collapse">
            <thead>
              <tr className="bg-secondary/40 border-b border-border text-xs uppercase font-extrabold tracking-wider text-muted-foreground">
                <th className="p-4">Name</th>
                <th className="p-4">Email</th>
                <th className="p-4">Created Date</th>
                <th className="p-4 text-right">Role</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border text-sm">
              {loadingUsers ? (
                <tr>
                  <td colSpan={4} className="p-4 text-center text-xs text-muted-foreground animate-pulse">
                    Loading users list...
                  </td>
                </tr>
              ) : (
                users?.map((u) => (
                  <tr key={u.id} className="hover:bg-secondary/10">
                    <td className="p-4 font-semibold text-foreground">
                      {u.firstName} {u.lastName}
                    </td>
                    <td className="p-4 text-muted-foreground">{u.email}</td>
                    <td className="p-4 text-muted-foreground">
                      {new Date(u.createdAt).toLocaleDateString()}
                    </td>
                    <td className="p-4 text-right">
                      <select
                        value={u.role}
                        onChange={(e) => updateRoleMutation.mutate({ userId: u.id, role: e.target.value })}
                        className="px-2.5 py-1 bg-secondary border border-border rounded-lg text-xs font-semibold focus:outline-none"
                      >
                        <option value="User">User</option>
                        <option value="Admin">Admin</option>
                      </select>
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>

      {/* Live Log Viewer Section */}
      <div className="bg-card text-card-foreground border border-border p-6 rounded-2xl shadow-sm space-y-4">
        <div className="flex items-center justify-between">
          <h3 className="text-lg font-bold tracking-tight text-foreground flex items-center space-x-2">
            <Terminal className="h-5 w-5 text-primary" />
            <span>DevOps Serilog Output (Last 100 lines)</span>
          </h3>
          <button
            onClick={handleRefreshAll}
            className="flex items-center space-x-1.5 px-3 py-1.5 bg-secondary text-foreground border border-border rounded-xl text-xs font-bold hover:bg-secondary/80 transition-all"
          >
            <RefreshCw className="h-3.5 w-3.5" />
            <span>Refresh Logs</span>
          </button>
        </div>

        <div className="bg-secondary/40 border border-border p-4 rounded-xl font-mono text-[11px] leading-relaxed max-h-96 overflow-y-auto space-y-1 scrollbar">
          {loadingLogs ? (
            <p className="text-muted-foreground animate-pulse">Reading logs file...</p>
          ) : (!logs?.lines || logs.lines.length === 0) ? (
            <p className="text-muted-foreground">No recent logging lines logged yet.</p>
          ) : (
            logs.lines.map((line, i) => (
              <div key={i} className={`p-1 rounded ${getLogLineColor(line)}`}>
                {line}
              </div>
            ))
          )}
        </div>
      </div>
    </div>
  );
};

export default Admin;
