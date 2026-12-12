import React from 'react';
import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import api from '../lib/axios';
import {
  Building2,
  Users,
  Calendar,
  FileText,
  DollarSign,
  TrendingUp,
  Activity,
  ArrowUpRight
} from 'lucide-react';
import { 
  Chart as ChartJS, 
  ArcElement, 
  Tooltip, 
  Legend, 
  CategoryScale, 
  LinearScale, 
  BarElement 
} from 'chart.js';
import { Doughnut, Bar } from 'react-chartjs-2';

ChartJS.register(ArcElement, Tooltip, Legend, CategoryScale, LinearScale, BarElement);

interface SummaryData {
  totalBusinesses: number;
  totalLeads: number;
  newLeads: number;
  contacted: number;
  meetings: number;
  proposals: number;
  clients: number;
  revenue: number;
  pipelineCounts: Record<number, number>;
}

interface TimelineItem {
  id: string;
  actionType: string;
  details: string;
  createdAt: string;
  leadId: string;
  businessName?: string;
}

interface DashboardLead {
  id: string;
  business: {
    name: string;
  };
  timelines?: {
    id: string;
    actionType: string;
    details: string;
    createdAt: string;
  }[];
}

const Dashboard: React.FC = () => {
  // Fetch summary
  const { data: summary, isLoading: loadingSummary } = useQuery<SummaryData>({
    queryKey: ['dashboard-summary'],
    queryFn: async () => {
      const res = await api.get('/api/lead/summary');
      return res.data;
    },
    refetchInterval: 5000 // Refresh every 5s for live dashboard updates!
  });

  // Fetch recent timeline logs from lead timelines or simulate
  const { data: timelines, isLoading: loadingTimelines } = useQuery<TimelineItem[]>({
    queryKey: ['dashboard-timeline'],
    queryFn: async () => {
      // Get all leads and merge timelines
      const res = await api.get('/api/lead?pageSize=10');
      const leadsList = res.data as DashboardLead[];
      const allTimelines: TimelineItem[] = [];
      leadsList.forEach((l) => {
        if (l.timelines) {
          l.timelines.forEach((t) => {
            allTimelines.push({
              ...t,
              leadId: l.id,
              businessName: l.business?.name
            });
          });
        }
      });
      return allTimelines.sort((a, b) => new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime()).slice(0, 8);
    }
  });

  if (loadingSummary || loadingTimelines) {
    return (
      <div className="h-96 flex items-center justify-center bg-background text-foreground font-sans">
        <div className="animate-spin rounded-full h-12 w-12 border-t-2 border-b-2 border-primary" />
      </div>
    );
  }

  const kpiCards = [
    { label: 'Discovered Businesses', value: summary?.totalBusinesses ?? 0, icon: Building2, color: 'text-blue-500 bg-blue-500/10' },
    { label: 'Total CRM Leads', value: summary?.totalLeads ?? 0, icon: Users, color: 'text-purple-500 bg-purple-500/10' },
    { label: 'New Leads', value: summary?.newLeads ?? 0, icon: ArrowUpRight, color: 'text-emerald-500 bg-emerald-500/10' },
    { label: 'Meetings Scheduled', value: summary?.meetings ?? 0, icon: Calendar, color: 'text-amber-500 bg-amber-500/10' },
    { label: 'Proposals Active', value: summary?.proposals ?? 0, icon: FileText, color: 'text-sky-500 bg-sky-500/10' },
    { label: 'Active Clients', value: summary?.clients ?? 0, icon: TrendingUp, color: 'text-indigo-500 bg-indigo-500/10' },
  ];

  // Pipeline status names matching the backend Enum
  const statusLabels = [
    'New',
    'Contacted',
    'Follow Up',
    'Meeting Scheduled',
    'Proposal Sent',
    'Negotiation',
    'Won',
    'Lost'
  ];

  // Map values based on pipelineCounts keys (which are integer values of Enum)
  const chartDataValues = [
    summary?.pipelineCounts?.[1] ?? 0,
    summary?.pipelineCounts?.[2] ?? 0,
    summary?.pipelineCounts?.[3] ?? 0,
    summary?.pipelineCounts?.[4] ?? 0,
    summary?.pipelineCounts?.[5] ?? 0,
    summary?.pipelineCounts?.[6] ?? 0,
    summary?.pipelineCounts?.[7] ?? 0,
    summary?.pipelineCounts?.[8] ?? 0,
  ];

  const doughnutData = {
    labels: statusLabels,
    datasets: [
      {
        data: chartDataValues,
        backgroundColor: [
          'rgba(99, 102, 241, 0.7)',  // Indigo
          'rgba(59, 130, 246, 0.7)',  // Blue
          'rgba(14, 165, 233, 0.7)',  // Sky
          'rgba(245, 158, 11, 0.7)',  // Amber
          'rgba(236, 72, 153, 0.7)',  // Pink
          'rgba(168, 85, 247, 0.7)',  // Purple
          'rgba(16, 185, 129, 0.7)',  // Emerald
          'rgba(239, 68, 68, 0.7)',   // Red
        ],
        borderColor: 'hsl(var(--border))',
        borderWidth: 1,
      },
    ],
  };

  const barData = {
    labels: statusLabels.slice(0, 6), // New -> Negotiation
    datasets: [
      {
        label: 'Active Leads',
        data: chartDataValues.slice(0, 6),
        backgroundColor: 'rgba(139, 92, 246, 0.8)', // Primary purple
        borderRadius: 8,
      },
    ],
  };

  const chartOptions = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: {
        position: 'bottom' as const,
        labels: {
          color: 'hsl(var(--foreground))',
          boxWidth: 12,
          font: { family: 'Outfit' }
        }
      }
    }
  };

  const barOptions = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: {
        display: false
      }
    },
    scales: {
      x: {
        grid: { display: false },
        ticks: { color: 'hsl(var(--muted-foreground))', font: { family: 'Outfit' } }
      },
      y: {
        grid: { color: 'hsl(var(--border))' },
        ticks: { color: 'hsl(var(--muted-foreground))', font: { family: 'Outfit' }, stepSize: 1 }
      }
    }
  };

  return (
    <div className="space-y-8 font-sans">
      {/* Simple 4-Step Flow */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3">
        {[
          { step: '1. Find Leads', desc: 'Search & import businesses', to: '/discovery' },
          { step: '2. Daily Auto-Leads', desc: 'Fresh daily potential leads', to: '/scheduled-leads' },
          { step: '3. CRM Pipeline', desc: 'Contact, pitch & close deals', to: '/crm' },
          { step: '4. Follow-ups', desc: 'Call or message due leads', to: '/follow-ups' },
        ].map((item) => (
          <Link
            key={item.to}
            to={item.to}
            className="rounded-xl border border-border bg-card px-4 py-3 hover:border-primary/40 hover:bg-secondary/40 transition-colors"
          >
            <p className="text-sm font-bold text-foreground">{item.step}</p>
            <p className="text-xs text-muted-foreground mt-0.5">{item.desc}</p>
          </Link>
        ))}
      </div>

      {/* Revenue Banner */}
      <div className="bg-gradient-to-r from-primary/20 via-indigo-500/10 to-transparent border border-primary/20 p-6 rounded-2xl flex items-center justify-between shadow-sm">
        <div className="space-y-1">
          <span className="text-xs uppercase font-extrabold tracking-wider text-primary">Projected Value</span>
          <h2 className="text-4xl font-extrabold tracking-tight text-foreground">
            ${(summary?.revenue ?? 0).toLocaleString()}
          </h2>
          <p className="text-xs text-muted-foreground">
            Estimated value computed from won clients ($1,500/ea) & active proposals ($500/ea)
          </p>
        </div>
        <div className="bg-primary text-primary-foreground p-4 rounded-full shadow-lg shadow-primary/30">
          <DollarSign className="h-8 w-8" />
        </div>
      </div>

      {/* KPI Cards Grid */}
      <div className="grid grid-cols-2 lg:grid-cols-3 xl:grid-cols-6 gap-6">
        {kpiCards.map((card, i) => {
          const Icon = card.icon;
          return (
            <div key={i} className="bg-card text-card-foreground border border-border p-5 rounded-2xl shadow-sm space-y-3">
              <div className="flex justify-between items-start">
                <span className="text-xs font-semibold text-muted-foreground leading-tight">
                  {card.label}
                </span>
                <div className={`p-2.5 rounded-xl ${card.color}`}>
                  <Icon className="h-5 w-5" />
                </div>
              </div>
              <p className="text-2xl font-bold tracking-tight">{card.value}</p>
            </div>
          );
        })}
      </div>

      {/* Charts section */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
        {/* Doughnut Chart */}
        <div className="bg-card text-card-foreground border border-border p-6 rounded-2xl shadow-sm lg:col-span-1 flex flex-col justify-between">
          <h3 className="text-sm font-bold uppercase tracking-wider text-muted-foreground mb-4">
            Pipeline Distribution
          </h3>
          <div className="h-64 relative flex items-center justify-center">
            {summary?.totalLeads === 0 ? (
              <p className="text-sm text-muted-foreground">No leads in pipeline. Discovered leads will show here.</p>
            ) : (
              <Doughnut data={doughnutData} options={chartOptions} />
            )}
          </div>
        </div>

        {/* Bar Chart */}
        <div className="bg-card text-card-foreground border border-border p-6 rounded-2xl shadow-sm lg:col-span-2 flex flex-col justify-between">
          <h3 className="text-sm font-bold uppercase tracking-wider text-muted-foreground mb-4">
            Outreach Progression
          </h3>
          <div className="h-64">
            {summary?.totalLeads === 0 ? (
              <div className="h-full flex items-center justify-center">
                <p className="text-sm text-muted-foreground">No leads in pipeline.</p>
              </div>
            ) : (
              <Bar data={barData} options={barOptions} />
            )}
          </div>
        </div>
      </div>

      {/* Recent activity & Timeline logs */}
      <div className="bg-card text-card-foreground border border-border p-6 rounded-2xl shadow-sm">
        <div className="flex items-center space-x-2 mb-6">
          <Activity className="h-5 w-5 text-primary" />
          <h3 className="text-lg font-bold tracking-tight text-foreground">
            Recent CRM Outreach & Audits
          </h3>
        </div>

        <div className="divide-y divide-border overflow-hidden">
          {(!timelines || timelines.length === 0) ? (
            <p className="text-sm text-muted-foreground py-4">No recent activity. Actions taken in the CRM will log here.</p>
          ) : (
            timelines.map((item) => (
              <div key={item.id} className="py-4 flex items-start space-x-4">
                <div className="bg-secondary p-2 rounded-xl text-primary shrink-0">
                  <Activity className="h-4 w-4" />
                </div>
                <div className="flex-1 min-w-0">
                  <div className="flex justify-between items-start">
                    <p className="text-sm font-semibold text-foreground truncate">
                      {item.businessName || 'Business Lead'}
                    </p>
                    <span className="text-xs text-muted-foreground">
                      {new Date(item.createdAt).toLocaleString(undefined, {
                        month: 'short',
                        day: 'numeric',
                        hour: '2-digit',
                        minute: '2-digit'
                      })}
                    </span>
                  </div>
                  <p className="text-xs text-muted-foreground mt-1">
                    <span className="font-bold text-primary mr-1 bg-primary/10 border border-primary/20 px-1.5 py-0.5 rounded uppercase tracking-wider text-[10px]">
                      {item.actionType}
                    </span>{' '}
                    {item.details}
                  </p>
                </div>
              </div>
            ))
          )}
        </div>
      </div>
    </div>
  );
};

export default Dashboard;
