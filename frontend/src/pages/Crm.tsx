import { Link, useSearchParams } from 'react-router-dom';
import { timelineText } from '../lib/discovery';
import React, { useState, useEffect } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import api from '../lib/axios';
import { safeHttpUrl } from '../lib/html';
import { toLocalDateTime, localDateToUtc } from '../lib/dates';
import AddClientModal from '../components/crm/AddClientModal';
import ClientImport from '../components/crm/ClientImport';
import OfficialContactCheck from '../components/crm/OfficialContactCheck';
import ContactBatchCheck from '../components/crm/ContactBatchCheck';
import { useAuth } from '../context/AuthContext';
import { motion, AnimatePresence } from 'framer-motion';
import {
  Tag,
  Calendar,
  RefreshCw,
  Download,
  AlertTriangle,
  CheckCircle,
  HelpCircle,
  X,
  Clock,
  ExternalLink,
  MessageSquare,
  MapPin,
  Plus, Phone, Mail, Sparkles, ChevronDown
} from 'lucide-react';

interface Business {
  businessStatus?: string;
  contactVerification?: { state: string; message: string; providerPhone?: string; sourceUrl?: string; checkedAt?: string; checkedPhone?: string };
  isDemo?: boolean;
  id: string;
  googlePlaceId: string;
  name: string;
  address: string;
  city?: string;
  phone?: string;
  website?: string;
  email?: string;
  rating: number;
  reviewCount: number;
  category: string;
  googleMapsUrl?: string;
  socialLinks?: string;
  websiteAnalysis?: {
    hasHttps: boolean;
    hasSsl: boolean;
    mobileFriendly: boolean;
    responsive: boolean;
    pageSpeedScore?: number | null;
    contactFormUrl?: string;
    detectedEmail?: string;
    whatsAppNumber?: string;
    socialLinks?: string;
    seoTitle?: string;
    seoDescription?: string;
    faviconUrl?: string;
    detectedTechStack?: string;
    websiteQualityScore: number;
    analyzedAt: string;
  };
  leadScore?: {
    finalScore: number;
    scoringDetails: string;
    calculatedAt: string;
  };
}

interface TimelineItem {
  id: string;
  actionType: string;
  details: string;
  createdAt: string;
}

interface Lead {
  id: string;
  businessId: string;
  status: number; // Enum: 1=New, 2=Contacted, 3=Follow Up, 4=Meeting, 5=Proposal, 6=Negotiation, 7=Won, 8=Lost
  notes?: string;
  tags?: string;
  reminderDate?: string;
  assignedUserId?: string;
  createdAt: string;
  business: Business;
  timelines?: TimelineItem[];
}

interface CrmUser {
  id: string;
  email: string;
  firstName: string;
  lastName: string;
  role: string;
}

const Crm: React.FC = () => {
  const whatsappMessage = (business: Business) => `Hi ${business.name}, we found your business listing and wanted to ask whether you are currently operating and if this is the right contact for website enquiries. ${!business.website ? 'We do not have a website recorded for your business. Do you have a current website you could share?' : 'Would you be interested in discussing your website needs?'}`;
  const queryClient = useQueryClient();
  const { user, activeCompany } = useAuth();

  const [searchParams] = useSearchParams();
  const [selectedLeadId, setSelectedLeadId] = useState<string | null>(() => searchParams.get('lead'));
  const [editingNotes, setEditingNotes] = useState('');
  const [editingTags, setEditingTags] = useState('');
  const [editingReminder, setEditingReminder] = useState('');
  const [exportFormat, setExportFormat] = useState('csv');
  const [exportStage, setExportStage] = useState('');
  const [exportCategory, setExportCategory] = useState('');
  const [exportCity, setExportCity] = useState('');
  const [exportWebsite, setExportWebsite] = useState('');
  const [exportSearch, setExportSearch] = useState('');
  const [exporting, setExporting] = useState(false);
  const [exportError, setExportError] = useState('');
  const [addClientOpen, setAddClientOpen] = useState(false);
  const [draggedLead, setDraggedLead] = useState<string | null>(null);
  const [dropColumn, setDropColumn] = useState<number | null>(null);
  const [collapsedStages, setCollapsedStages] = useState<Record<number, boolean>>({});
  const [editDetailsOpen, setEditDetailsOpen] = useState(false);
  const [detailsForm, setDetailsForm] = useState({ name: '', category: '', phone: '', email: '', website: '', city: '', address: '' });
  const [aiPitch, setAiPitch] = useState<{ salesHook: string; recommendedService: string; whatsappPitch: string; emailSubject: string; emailBody: string; callOpener: string } | null>(null);
  const [aiNoteAdvice, setAiNoteAdvice] = useState<{ cleanSummary: string; suggestedStage: string; nextAction: string } | null>(null);

  // Fetch leads
  const { data: leads, isLoading } = useQuery<Lead[]>({
    queryKey: ['leads'],
    queryFn: async () => {
      const allLeads: Lead[] = [];
      const pageSize = 100;
      for (let page = 1; ; page++) {
        const res = await api.get<Lead[]>('/api/lead', { params: { page, pageSize } });
        allLeads.push(...res.data);
        if (res.data.length < pageSize) return allLeads;
      }
    }
  });

  // Fetch selected lead details
  const { data: activeLeadData, refetch: refetchActiveLead } = useQuery<Lead>({
    queryKey: ['lead-details', selectedLeadId],
    queryFn: async () => {
      const res = await api.get(`/api/lead/${selectedLeadId}`);
      return res.data;
    },
    enabled: !!selectedLeadId,
  });

  const activeLead = activeLeadData as Lead | undefined;
  const [verificationTime, setVerificationTime] = useState(() => Date.now());
  useEffect(() => {
    const timer = window.setInterval(() => setVerificationTime(Date.now()), 30000);
    return () => window.clearInterval(timer);
  }, []);
  const permanentlyClosed = (business: Business) => ['CLOSEDPERMANENTLY', 'PERMANENTLYCLOSED'].includes((business.businessStatus || '').replace(/[^a-z]/gi, '').toUpperCase());
  const contactReady = (business: Business) => !permanentlyClosed(business) && ['Matched', 'WebsiteMatched'].includes(business.contactVerification?.state || '') && !!business.contactVerification?.providerPhone && business.contactVerification.checkedPhone === business.phone && !!business.contactVerification.checkedAt && verificationTime - Date.parse(business.contactVerification.checkedAt) < 86400000;
  const verifyContactMutation = useMutation({
    mutationFn: async (id: string) => (await api.post(`/api/lead/${id}/verify-contact`)).data,
    onSuccess: () => { queryClient.invalidateQueries({ queryKey: ['leads'] }); queryClient.invalidateQueries({ queryKey: ['lead-details'] }); },
  });

  useEffect(() => {
    if (activeLead) {
      // eslint-disable-next-line react-hooks/set-state-in-effect
      setEditingNotes(activeLead.notes || '');
      setEditingTags(activeLead.tags || '');
      setEditingReminder(toLocalDateTime(activeLead.reminderDate).slice(0, 10));
      setAiPitch(null);
      setAiNoteAdvice(null);
    }
  }, [activeLead]);

  // Fetch users for assignment
  const { data: users } = useQuery<CrmUser[]>({
    queryKey: ['admin-users'],
    queryFn: async () => {
      const res = await api.get('/api/admin/users');
      return res.data;
    },
    enabled: user?.role === 'Admin',
    retry: false
  });

  // Pipeline status definitions
  const columns = [
    { id: 1, label: 'New Lead', color: 'bg-indigo-500/10 text-indigo-400 border-indigo-500/30' },
    { id: 2, label: 'Contacted', color: 'bg-blue-500/10 text-blue-400 border-blue-500/30' },
    { id: 3, label: 'Follow Up', color: 'bg-sky-500/10 text-sky-400 border-sky-500/30' },
    { id: 4, label: 'Meeting Scheduled', color: 'bg-amber-500/10 text-amber-400 border-amber-500/30' },
    { id: 5, label: 'Proposal Sent', color: 'bg-pink-500/10 text-pink-400 border-pink-500/30' },
    { id: 6, label: 'Negotiation', color: 'bg-purple-500/10 text-purple-400 border-purple-500/30' },
    { id: 7, label: 'Won', color: 'bg-emerald-500/10 text-emerald-400 border-emerald-500/30' },
    { id: 8, label: 'Lost', color: 'bg-rose-500/10 text-rose-400 border-rose-500/30' }
  ];

  // Lead status updates
  const updateStatusMutation = useMutation({
    mutationFn: async ({ id, status }: { id: string; status: number }) => {
      return await api.put(`/api/lead/${id}/status`, { status });
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['leads'] });
      queryClient.invalidateQueries({ queryKey: ['dashboard-summary'] });
      if (selectedLeadId) refetchActiveLead();
    }
  });

  const updateDetailsMutation = useMutation({
    mutationFn: async ({ id, data }: { id: string; data: typeof detailsForm }) => {
      return await api.put(`/api/lead/${id}/details`, data);
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['leads'] });
      queryClient.invalidateQueries({ queryKey: ['workspace'] });
      setEditDetailsOpen(false);
      if (selectedLeadId) refetchActiveLead();
    }
  });

  // Lead notes updates
  const updateNotesMutation = useMutation({
    mutationFn: async ({ id, notes }: { id: string; notes: string }) => {
      return await api.put(`/api/lead/${id}/notes`, { notes });
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['leads'] });
      if (selectedLeadId) refetchActiveLead();
    }
  });

  // Lead tags updates
  const updateTagsMutation = useMutation({
    mutationFn: async ({ id, tags }: { id: string; tags: string }) => {
      return await api.put(`/api/lead/${id}/tags`, { tags });
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['leads'] });
      if (selectedLeadId) refetchActiveLead();
    }
  });

  // Lead reminder updates
  const updateReminderMutation = useMutation({
    mutationFn: async ({ id, reminderDate }: { id: string; reminderDate: string | null }) => {
      return await api.put(`/api/lead/${id}/reminder`, { reminderDate });
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['leads'] });
      queryClient.invalidateQueries({ queryKey: ['workspace'] });
      if (selectedLeadId) refetchActiveLead();
    }
  });

  // Lead assign user updates
  const assignUserMutation = useMutation({
    mutationFn: async ({ id, assignedUserId }: { id: string; assignedUserId: string | null }) => {
      return await api.put(`/api/lead/${id}/assign`, { assignedUserId });
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['leads'] });
      if (selectedLeadId) refetchActiveLead();
    }
  });

  // Re-run website analysis audit
  const reauditMutation = useMutation({
    mutationFn: async (id: string) => {
      return await api.post(`/api/lead/${id}/analyze`);
    },
    onSuccess: () => {
      alert('Analysis has been triggered and queued in the background.');
      queryClient.invalidateQueries({ queryKey: ['leads'] });
      if (selectedLeadId) refetchActiveLead();
    }
  });

  const aiPitchMutation = useMutation({
    mutationFn: async (leadId: string) => {
      const companyName = activeCompany === 'emblingo' ? 'Emblingo Technologies' : activeCompany === 'neoriz' ? 'Neoriz Solutions' : 'Our IT Agency';
      return (await api.post('/api/assistant/lead-pitch', { leadId, companyName })).data;
    },
    onSuccess: (data) => setAiPitch(data),
    onError: (err: unknown) => alert((err as { response?: { data?: { message?: string } } })?.response?.data?.message || 'AI Pitch unavailable right now.'),
  });

  const aiSummarizeMutation = useMutation({
    mutationFn: async ({ leadId, notes }: { leadId: string; notes: string }) =>
      (await api.post('/api/assistant/summarize-notes', { leadId, notes })).data,
    onSuccess: (data) => {
      setAiNoteAdvice(data);
    },
    onError: (err: unknown) => alert((err as { response?: { data?: { message?: string } } })?.response?.data?.message || 'AI Summarize unavailable right now.'),
  });

  const exportCategories = [...new Set((leads || []).map(l => l.business.category?.trim()).filter((v): v is string => !!v))].sort();
  const exportCities = [...new Set((leads || []).map(l => l.business.city?.trim()).filter((v): v is string => !!v))].sort();
  const exportCount = (leads || []).filter(l =>
    (!exportStage || l.status === Number(exportStage)) &&
    (!exportCategory || l.business.category?.trim().toLowerCase() === exportCategory.toLowerCase()) &&
    (!exportCity || l.business.city?.trim().toLowerCase() === exportCity.toLowerCase()) &&
    (!exportWebsite || (exportWebsite === 'unrecorded') === !l.business.website?.trim()) &&
    (!exportSearch.trim() || [l.business.name, l.business.phone, l.business.email, l.tags].some(v => v?.toLowerCase().includes(exportSearch.trim().toLowerCase())))
  ).length;
  const handleExport = async () => {
    setExporting(true);
    setExportError('');
    try {
      const response = await api.get('/api/lead/export', { params: {
        format: exportFormat, status: exportStage || undefined, category: exportCategory || undefined,
        city: exportCity || undefined, website: exportWebsite || undefined, search: exportSearch.trim() || undefined
      }, responseType: 'blob' });
      const url = URL.createObjectURL(response.data);
      const link = document.createElement('a');
      link.href = url;
      link.download = `leads_${exportStage ? columns.find(c => c.id === Number(exportStage))?.label.replaceAll(' ', '-') : 'all-stages'}_${new Date().toISOString().slice(0, 10)}.` + (exportFormat === 'excel' ? 'xlsx' : exportFormat);
      document.body.appendChild(link);
      link.click();
      link.remove();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch {
      setExportError('Could not export leads. Please try again.');
    } finally {
      setExporting(false);
    }
  };

  const getOpportunityColor = (score: number) => {
    if (score >= 50) return 'text-rose-500 bg-rose-500/10 border-rose-500/20';
    if (score >= 30) return 'text-amber-500 bg-amber-500/10 border-amber-500/20';
    return 'text-emerald-500 bg-emerald-500/10 border-emerald-500/20';
  };

  return (
    <div className="space-y-4 min-w-0 flex flex-col font-sans">
      {/* Exporter & Actions Header */}
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4 bg-card text-card-foreground border border-border p-5 rounded-2xl shadow-sm">
        <div className="space-y-1">
          <h2 className="text-lg font-bold tracking-tight text-foreground">Company Sales Pipeline</h2>
          <p className="text-xs text-muted-foreground">Manage deals, follow-ups and account activity</p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <select
            aria-label="Export file format"
            value={exportFormat}
            onChange={(e) => setExportFormat(e.target.value)}
            className="px-3 py-2 bg-secondary/50 border border-border rounded-xl text-sm focus:outline-none"
          >
            <option value="csv">CSV Dataset</option>
            <option value="excel">Excel Document</option>
            <option value="json">JSON Dataset</option>
            <option value="pdf">PDF Document</option>
          </select>
          <button
            type="button"
            onClick={() => setAddClientOpen(true)}
            className="flex items-center space-x-2 px-4 py-2 bg-secondary text-foreground border border-border font-bold rounded-xl hover:bg-secondary/80 transition-all duration-200 text-sm"
          >
            <Plus className="h-4 w-4" />
            <span>Add Client</span>
          </button>
          <button
            onClick={handleExport}
            disabled={exporting || isLoading || !exportCount}
            className="flex items-center space-x-2 px-4 py-2 bg-primary text-primary-foreground font-bold rounded-xl shadow-lg shadow-primary/20 hover:bg-primary/95 transition-all duration-200 text-sm disabled:opacity-50"
          >
            <Download className="h-4 w-4" />
            <span>{exporting ? 'Exporting…' : `Export ${exportCount} leads`}</span>
          </button>
        </div>
      </div>

      <section aria-label="Export filters" className="rounded-2xl border border-border bg-card p-4 space-y-3">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h3 className="font-semibold text-sm">Filter your export</h3>
          <button type="button" className="text-sm text-primary" onClick={() => { setExportStage(''); setExportCategory(''); setExportCity(''); setExportWebsite(''); setExportSearch(''); }}>Reset filters</button>
        </div>
        <div className="grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-5 gap-3 text-sm">
          <label className="space-y-1"><span>Pipeline stage</span><select className="w-full bg-secondary border border-border rounded-lg p-2" value={exportStage} onChange={e => setExportStage(e.target.value)}><option value="">All stages</option>{columns.map(c => <option key={c.id} value={c.id}>{c.label}</option>)}</select></label>
          <label className="space-y-1"><span>Business category</span><select className="w-full bg-secondary border border-border rounded-lg p-2" value={exportCategory} onChange={e => setExportCategory(e.target.value)}><option value="">All categories</option>{exportCategories.map(c => <option key={c}>{c}</option>)}</select></label>
          <label className="space-y-1"><span>City</span><select className="w-full bg-secondary border border-border rounded-lg p-2" value={exportCity} onChange={e => setExportCity(e.target.value)}><option value="">All cities</option>{exportCities.map(c => <option key={c}>{c}</option>)}</select></label>
          <label className="space-y-1"><span>Website record</span><select className="w-full bg-secondary border border-border rounded-lg p-2" value={exportWebsite} onChange={e => setExportWebsite(e.target.value)}><option value="">All website records</option><option value="recorded">Website recorded</option><option value="unrecorded">No website recorded</option></select></label>
          <label className="space-y-1"><span>Search</span><input className="w-full bg-secondary border border-border rounded-lg p-2" placeholder="Name, phone, email or tag" value={exportSearch} onChange={e => setExportSearch(e.target.value)} /></label>
        </div>
        <p className="text-xs text-muted-foreground">{isLoading ? 'Loading export count…' : `${exportCount} matching leads`}. These filters apply to exports only, including saved closed businesses. “No website recorded” does not confirm website absence.</p>
        {exportError && <p role="alert" className="text-sm text-destructive">{exportError}</p>}
      </section>

      <ClientImport />
      <ContactBatchCheck />
      <div className="rounded-xl border border-amber-500/30 bg-amber-500/5 p-3 text-sm text-muted-foreground">
        Permanently closed businesses are excluded. Use Agent website check to gather official contact evidence and send changes for review. Unconfirmed or conflicting numbers cannot open Call or WhatsApp.
        {!!leads?.filter(l => permanentlyClosed(l.business)).length && <span className="block mt-1">{leads.filter(l => permanentlyClosed(l.business)).length} permanently closed business(es) excluded from this pipeline.</span>}
      </div>
      {verifyContactMutation.isError && <p role="alert" className="text-sm text-destructive">Verification failed. Contact details remain unconfirmed. Please retry.</p>}
      <div className="flex flex-wrap justify-between gap-2 text-sm"><Link to="/scheduled-leads" className="font-semibold text-primary">View daily website opportunities →</Link><span className="text-muted-foreground">Drag a card or use its Status control to change stage. Scroll down to see all stages.</span></div>
      {updateStatusMutation.isError && <p role="alert" className="text-sm text-destructive">Stage could not be saved. Please try again.</p>}
      {/* Natural page scrolling keeps every card and stage reachable. */}
      <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-4 items-start gap-3 pb-4 pt-2">
        {isLoading ? (
          <div className="w-full flex items-center justify-center">
            <div className="animate-spin rounded-full h-12 w-12 border-t-2 border-b-2 border-primary" />
          </div>
        ) : (
          columns.map((col) => {
            const columnLeads = leads?.filter((l) => l.status === col.id && !permanentlyClosed(l.business)) || [];
            return (
              <div key={col.id}
                onDragOver={e => { if (draggedLead && !updateStatusMutation.isPending) { e.preventDefault(); setDropColumn(col.id); } }}
                onDragLeave={e => { if (!e.currentTarget.contains(e.relatedTarget as Node)) setDropColumn(null); }}
                onDrop={e => { e.preventDefault(); const id = e.dataTransfer.getData('text/plain'); if (id === draggedLead && leads?.some(l => l.id === id && l.status !== col.id) && !updateStatusMutation.isPending) updateStatusMutation.mutate({ id, status: col.id }); setDraggedLead(null); setDropColumn(null); }}
                className={`min-w-0 flex flex-col bg-secondary/10 border rounded-2xl p-3 transition-colors ${dropColumn === col.id ? 'border-primary bg-primary/10' : 'border-border'}`}>
                {/* Column header */}
                <button
                  type="button"
                  aria-expanded={!collapsedStages[col.id]}
                  aria-controls={`stage-leads-${col.id}`}
                  aria-label={`${collapsedStages[col.id] ? 'Expand' : 'Collapse'} ${col.label} stage`}
                  onClick={() => setCollapsedStages(current => ({ ...current, [col.id]: !current[col.id] }))}
                  className={`w-full p-3 border rounded-xl flex justify-between items-center gap-2 ${col.color} font-bold text-sm tracking-tight shrink-0 shadow-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary`}
                >
                  <span>{col.label}</span>
                  <span className="ml-auto bg-foreground/10 px-2.5 py-0.5 rounded-full text-xs text-foreground">
                    {columnLeads.length}
                  </span>
                  <ChevronDown aria-hidden="true" className={`h-4 w-4 shrink-0 transition-transform ${collapsedStages[col.id] ? '' : 'rotate-180'}`} />
                </button>

                {/* Column leads lists */}
                <div id={`stage-leads-${col.id}`} hidden={!!collapsedStages[col.id]} className="mt-4 space-y-3">
                  {columnLeads.length === 0 ? (
                    <div className="h-24 border border-dashed border-border rounded-xl flex items-center justify-center">
                      <span className="text-xs text-muted-foreground">No leads in column</span>
                    </div>
                  ) : (
                    columnLeads.map((lead) => {
                      const leadValScore = lead.business.leadScore?.finalScore ?? 0;
                      return (
                        <motion.div
                          key={lead.id}
                          layoutId={lead.id}
                          draggable={!updateStatusMutation.isPending}
                          onDragStartCapture={e => { e.dataTransfer.setData('text/plain', lead.id); e.dataTransfer.effectAllowed = 'move'; setDraggedLead(lead.id); }}
                          onDragEndCapture={() => { setDraggedLead(null); setDropColumn(null); }}
                          role="button"
                          tabIndex={0}
                          onKeyDown={e => { if (e.target === e.currentTarget && (e.key === 'Enter' || e.key === ' ')) { e.preventDefault(); setSelectedLeadId(lead.id); } }}
                          onClick={() => setSelectedLeadId(lead.id)}
                          className="bg-card text-card-foreground border border-border hover:border-primary/40 p-4 rounded-xl shadow-sm cursor-pointer space-y-3 group transition-all duration-200 hover:scale-[1.01]"
                        >
                          <div>
                            <h4 className="text-sm font-bold text-foreground line-clamp-2 leading-snug group-hover:text-primary transition-colors">
                              {lead.business.name}
                            </h4>
                            <p className="text-xs text-muted-foreground line-clamp-1 mt-0.5">
                              {lead.business.category}
                            </p>
                            <p className="mt-2 text-xs text-muted-foreground">{lead.business.city || lead.business.address}</p>
                            <p className="mt-1 text-xs text-muted-foreground">{lead.business.phone || lead.business.email || 'Contact details missing'}</p>
                            <div className="mt-3 space-y-2" onClick={e => e.stopPropagation()} onKeyDown={e => e.stopPropagation()}>
                              <p className={`text-xs ${contactReady(lead.business) ? 'text-emerald-400' : 'text-amber-400'}`}>{contactReady(lead.business) ? lead.business.contactVerification?.state === 'WebsiteMatched' ? 'Official website match — human reviewed' : 'Phone matches Google Places' : lead.business.contactVerification?.state === 'Conflict' ? 'Phone conflict — outreach paused' : 'Phone unconfirmed — check before outreach'}</p>
                              {lead.business.contactVerification && <p className="text-xs text-muted-foreground">{lead.business.contactVerification.message}</p>}
                              {lead.business.contactVerification?.providerPhone && <p className="text-xs text-muted-foreground">Reference phone: {lead.business.contactVerification.providerPhone}</p>}
                              <button type="button" onClick={() => setSelectedLeadId(lead.id)} className="rounded-lg bg-primary/15 border border-primary/30 px-3 py-2 text-xs font-semibold text-primary">Agent website check</button>
                              <button type="button" disabled={verifyContactMutation.isPending} onClick={() => verifyContactMutation.mutate(lead.id)} className="rounded-lg border border-border px-3 py-2 text-xs font-semibold hover:bg-secondary disabled:opacity-50">{verifyContactMutation.isPending && verifyContactMutation.variables === lead.id ? 'Checking…' : 'Check phone & opening status'}</button>
                            </div>
                          </div>

                          {lead.tags?.split(';').includes('needs-verification') && <div className="rounded-lg border border-amber-500/30 bg-amber-500/10 p-2 text-xs text-amber-600 dark:text-amber-300"><strong>Needs verification</strong><p>No website recorded. Website and contact checks are incomplete.</p></div>}
                          <div className="flex items-center justify-between gap-2 pt-2 border-t border-border/50">
                            {/* Deficiency / Opportunity score */}
                            <div className={`px-2 py-0.5 border rounded text-[10px] font-bold ${getOpportunityColor(leadValScore)}`}>
                              {lead.tags?.split(';').includes('needs-verification') ? 'Verification pending' : lead.business.leadScore ? `Website gap: ${leadValScore}` : 'Audit pending'}
                            </div>
                            
                            {/* Reminder indicator */}
                            {lead.reminderDate && (
                              <div className="text-amber-500 flex items-center space-x-1">
                                <Calendar className="h-3.5 w-3.5" />
                                <span className="text-[10px] font-bold">Set</span>
                              </div>
                            )}
                          </div>
                          <label className="block space-y-1 text-xs font-semibold" onClick={e => e.stopPropagation()} onKeyDown={e => e.stopPropagation()} onDragStart={e => { e.preventDefault(); e.stopPropagation(); }}>
                            <span className="text-muted-foreground">Status</span>
                            <select
                              aria-label={`Status for ${lead.business.name}`}
                              value={lead.status}
                              disabled={updateStatusMutation.isPending}
                              onChange={e => updateStatusMutation.mutate({ id: lead.id, status: Number(e.target.value) })}
                              className="w-full min-h-10 rounded-lg border border-border bg-background px-2 py-2 text-foreground focus:outline-none focus:ring-2 focus:ring-primary disabled:opacity-50"
                            >
                              {columns.map(stage => <option key={stage.id} value={stage.id}>{stage.label}</option>)}
                            </select>
                          </label>
                        </motion.div>
                      );
                    })
                  )}
                </div>
              </div>
            );
          })
        )}
      </div>

      {/* Detailed dialog inspection modal overlay */}
      <AnimatePresence>
        {selectedLeadId && activeLead && (
          <div className="fixed inset-0 bg-background/80 backdrop-blur-sm z-50 flex items-center justify-center p-4">
            <motion.div
              initial={{ opacity: 0, scale: 0.95, y: 15 }}
              animate={{ opacity: 1, scale: 1, y: 0 }}
              exit={{ opacity: 0, scale: 0.95, y: 15 }}
              className="bg-card border border-border w-full max-w-4xl max-h-[90vh] overflow-y-auto rounded-2xl shadow-2xl p-4 sm:p-8 [overflow-wrap:anywhere] relative flex flex-col justify-between"
            >
              {/* Close Button */}
              <button
                aria-label="Close account details"
                onClick={() => setSelectedLeadId(null)}
                className="absolute top-6 right-6 p-2 rounded-full hover:bg-secondary text-muted-foreground hover:text-foreground transition-all duration-200"
              >
                <X className="h-6 w-6" />
              </button>

              <div className="space-y-6">
                {/* Header info */}
                <div className="space-y-1">
                  <span className="text-xs font-bold text-primary bg-primary/10 border border-primary/20 px-2.5 py-1 rounded-full uppercase tracking-wider">
                    {activeLead.business.category}
                  </span>
                  <div className="flex flex-wrap items-center justify-between gap-2 pt-2">
                    <h3 className="text-2xl font-bold tracking-tight text-foreground">
                      {activeLead.business.name}
                    </h3>
                    <button
                      type="button"
                      onClick={() => {
                        setDetailsForm({
                          name: activeLead.business.name || '',
                          category: activeLead.business.category || '',
                          phone: activeLead.business.phone || '',
                          email: activeLead.business.email || '',
                          website: activeLead.business.website || '',
                          city: activeLead.business.city || '',
                          address: activeLead.business.address || ''
                        });
                        setEditDetailsOpen(v => !v);
                      }}
                      className="text-xs font-semibold text-primary border border-primary/30 rounded-lg px-3 py-1.5 hover:bg-primary/10"
                    >
                      {editDetailsOpen ? 'Cancel Edit' : 'Edit Client Info'}
                    </button>
                  </div>
                  {editDetailsOpen && (
                    <form
                      onSubmit={(e) => { e.preventDefault(); updateDetailsMutation.mutate({ id: activeLead.id, data: detailsForm }); }}
                      className="mt-3 grid grid-cols-1 sm:grid-cols-2 gap-3 rounded-xl border border-border bg-secondary/30 p-4"
                    >
                      <input required value={detailsForm.name} onChange={e => setDetailsForm({ ...detailsForm, name: e.target.value })} placeholder="Client Name" className="px-3 py-2 rounded-lg border border-border bg-background text-sm" />
                      <input value={detailsForm.category} onChange={e => setDetailsForm({ ...detailsForm, category: e.target.value })} placeholder="Category" className="px-3 py-2 rounded-lg border border-border bg-background text-sm" />
                      <input value={detailsForm.phone} onChange={e => setDetailsForm({ ...detailsForm, phone: e.target.value })} placeholder="Phone" className="px-3 py-2 rounded-lg border border-border bg-background text-sm" />
                      <input type="email" value={detailsForm.email} onChange={e => setDetailsForm({ ...detailsForm, email: e.target.value })} placeholder="Email" className="px-3 py-2 rounded-lg border border-border bg-background text-sm" />
                      <input value={detailsForm.website} onChange={e => setDetailsForm({ ...detailsForm, website: e.target.value })} placeholder="Website" className="px-3 py-2 rounded-lg border border-border bg-background text-sm" />
                      <input value={detailsForm.city} onChange={e => setDetailsForm({ ...detailsForm, city: e.target.value })} placeholder="City" className="px-3 py-2 rounded-lg border border-border bg-background text-sm" />
                      <input value={detailsForm.address} onChange={e => setDetailsForm({ ...detailsForm, address: e.target.value })} placeholder="Address" className="sm:col-span-2 px-3 py-2 rounded-lg border border-border bg-background text-sm" />
                      <div className="sm:col-span-2 flex justify-end">
                        <button type="submit" disabled={updateDetailsMutation.isPending} className="px-4 py-1.5 rounded-lg bg-primary text-primary-foreground text-xs font-semibold">
                          {updateDetailsMutation.isPending ? 'Saving...' : 'Save Client Info'}
                        </button>
                      </div>
                    </form>
                  )}
                    {activeLead.business.isDemo && (
                      <p className="text-xs text-amber-500">Demo data — audit results are examples. Live website audits are disabled for this fixture.</p>
                    )}
                  <p className="text-xs text-muted-foreground flex items-center space-x-1">
                    <MapPin className="h-4 w-4 text-primary shrink-0" />
                    <span>{activeLead.business.address}</span>
                  </p>
                </div>

                <div className="grid grid-cols-1 md:grid-cols-3 gap-6 pt-4 border-t border-border">
                  {/* Left Column: Deficiencies & Audit details */}
                  <div className="md:col-span-2 space-y-6">
                    <div className="space-y-3">
                      <div className="flex justify-between items-center">
                        <h4 className="text-sm font-bold uppercase tracking-wider text-muted-foreground">
                          Saved Website Audit
                        </h4>
                        <button
                          onClick={() => reauditMutation.mutate(activeLead.id)}
                          disabled={reauditMutation.isPending || activeLead.business.isDemo}
                          className="flex items-center space-x-1.5 px-3 py-1 bg-secondary text-foreground hover:bg-secondary/80 border border-border rounded-lg text-xs font-bold transition-all"
                        >
                          <RefreshCw className={`h-3.5 w-3.5 ${reauditMutation.isPending ? 'animate-spin' : ''}`} />
                          <span>Re-Audit</span>
                        </button>
                      </div>

                      {/* Technical audit results list */}
                      <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                        <div className="border border-border p-4 rounded-xl space-y-2">
                          <span className="text-[10px] font-bold uppercase tracking-wider text-muted-foreground">Technical Health</span>
                          <div className="space-y-1.5 text-xs font-semibold">
                            <div className="flex items-center space-x-2">
                              {activeLead.business.websiteAnalysis?.hasHttps ? (
                                <CheckCircle className="h-4.5 w-4.5 text-emerald-500" />
                              ) : (
                                <AlertTriangle className="h-4.5 w-4.5 text-rose-500" />
                              )}
                              <span>HTTPS: {!activeLead.business.website || !activeLead.business.websiteAnalysis ? 'Not measured' : activeLead.business.websiteAnalysis.hasHttps ? 'Detected' : 'Not detected'}</span>
                            </div>
                            <div className="flex items-center space-x-2">
                              {activeLead.business.websiteAnalysis?.responsive ? (
                                <CheckCircle className="h-4.5 w-4.5 text-emerald-500" />
                              ) : (
                                <AlertTriangle className="h-4.5 w-4.5 text-rose-500" />
                              )}
                              <span>Viewport signal: {!activeLead.business.website || !activeLead.business.websiteAnalysis ? 'Not measured' : activeLead.business.websiteAnalysis.mobileFriendly ? 'Detected' : 'Not detected'}</span>
                            </div>
                            <div className="flex items-center space-x-2 text-muted-foreground">
                              <HelpCircle className="h-4.5 w-4.5 text-indigo-400" />
                              <span>Stack: {activeLead.business.websiteAnalysis?.detectedTechStack || 'Not detected'}</span>
                            </div>
                          </div>
                        </div>

                        <div className="border border-border p-4 rounded-xl space-y-2">
                          <span className="text-[10px] font-bold uppercase tracking-wider text-muted-foreground">Contact & 1-Click Outreach</span>
                          <div className="space-y-1.5 text-xs font-semibold">
                            <div className="text-foreground">
                              Email: <span className="text-muted-foreground font-medium">{activeLead.business.email || activeLead.business.websiteAnalysis?.detectedEmail || 'Missing'}</span>
                            </div>
                            <div className="text-foreground">
                              Phone: {activeLead.business.phone ? <a href={`https://wa.me/${activeLead.business.phone.replace(/\D/g, '').replace(/^00/, '')}`} target="_blank" rel="noopener noreferrer" className="text-primary underline">{activeLead.business.phone}</a> : 'Missing'}
                            </div>
                            <div className="flex flex-wrap gap-2 pt-1">
                              {activeLead.business.phone && contactReady(activeLead.business) && (
                                <a
                                  href={`tel:${activeLead.business.phone}`}
                                  className="inline-flex items-center gap-1 rounded-lg border border-border bg-secondary px-2.5 py-1 text-xs font-semibold text-foreground hover:bg-secondary/80"
                                >
                                  <Phone className="h-3 w-3" /> Call
                                </a>
                              )}
                              {activeLead.business.phone && contactReady(activeLead.business) && (
                                <a
                                  href={`https://wa.me/${(activeLead.business.contactVerification?.providerPhone || '').replace(/\D/g, '').replace(/^00/, '')}?text=${encodeURIComponent(
                                    whatsappMessage(activeLead.business)
                                  )}`}
                                  target="_blank"
                                  rel="noreferrer"
                                  className="inline-flex items-center gap-1 rounded-lg bg-emerald-500/15 border border-emerald-500/30 px-2.5 py-1 text-xs font-semibold text-emerald-700 dark:text-emerald-300 hover:bg-emerald-500/25"
                                >
                                  <MessageSquare className="h-3 w-3" /> WhatsApp
                                </a>
                              )}
                              {(activeLead.business.email || activeLead.business.websiteAnalysis?.detectedEmail) && (
                                <a
                                  href={`mailto:${activeLead.business.email || activeLead.business.websiteAnalysis?.detectedEmail}?subject=${encodeURIComponent(`Quick idea for ${activeLead.business.name}`)}`}
                                  className="inline-flex items-center gap-1 rounded-lg bg-primary/10 border border-primary/30 px-2.5 py-1 text-xs font-semibold text-primary hover:bg-primary/20"
                                >
                                  <Mail className="h-3 w-3" /> Email
                                </a>
                              )}
                            </div>
                            <div className="rounded-lg border border-border p-3 space-y-2">
                              {activeLead.business.phone && <>
                                <a href={`https://wa.me/${activeLead.business.phone.replace(/\D/g, '').replace(/^00/, '')}`} target="_blank" rel="noopener noreferrer" className="inline-flex items-center gap-1 rounded-lg border border-border px-3 py-2"><MessageSquare className="h-3 w-3" /> Open WhatsApp</a>
                                <p className="font-normal text-muted-foreground">Tap the name or number in WhatsApp to view the business profile. Opening it sends no message and does not verify this lead.</p>
                                <button type="button" disabled={updateNotesMutation.isPending} onClick={() => {
                                  if (window.confirm(`Have you checked the WhatsApp profile for ${activeLead.business.phone} and confirmed it belongs to ${activeLead.business.name}?`)) {
                                    updateNotesMutation.mutate({ id: activeLead.id, notes: `${activeLead.notes || ''}\n[WhatsApp profile manually verified] ${activeLead.business.phone} — ${new Date().toISOString()}`.trim() });
                                  }
                                }} className="rounded-lg border border-border px-3 py-2 disabled:opacity-50">Mark manually verified</button>
                                <p className="font-normal text-muted-foreground">Saves your profile review in lead notes. Independent contact verification remains separate.</p>
                                {updateNotesMutation.isError && <p role="alert" className="text-destructive">Could not save the review. Please try again.</p>}
                              </>}
                              <p className="font-semibold">WhatsApp draft</p>
                              <p className="font-normal text-muted-foreground">{whatsappMessage(activeLead.business)}</p>
                              {!contactReady(activeLead.business) && <p className="text-amber-400">Call and prepared outreach are paused until a Google Places match or a human-reviewed official website match is recorded.</p>}
                              <button type="button" disabled={verifyContactMutation.isPending} onClick={() => verifyContactMutation.mutate(activeLead.id)} className="rounded-lg border border-border px-3 py-2">Check phone & opening status</button>
                              {activeLead.business.contactVerification && <p className="text-muted-foreground">{activeLead.business.contactVerification.message}</p>}
                            </div>
                            {safeHttpUrl(activeLead.business.websiteAnalysis?.contactFormUrl) && (
                              <a href={safeHttpUrl(activeLead.business.websiteAnalysis?.contactFormUrl)} target="_blank" rel="noreferrer" className="text-primary hover:underline flex items-center space-x-1">
                                <span>Contact Page URL</span>
                                <ExternalLink className="h-3 w-3" />
                              </a>
                            )}
                          </div>
                        </div>
                      </div>
                    </div>

                    {/* AI Pitch & Strategy */}
                    <OfficialContactCheck key={activeLead.id} leadId={activeLead.id} website={activeLead.business.website} city={activeLead.business.city} />
                    <div className="rounded-xl border border-primary/25 bg-primary/5 p-4 space-y-3">
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <span className="text-xs font-bold uppercase tracking-wider text-primary flex items-center gap-1.5">
                          <Sparkles className="h-4 w-4" /> Sales conversation brief
                        </span>
                        <button
                          type="button"
                          onClick={() => aiPitchMutation.mutate(activeLead.id)}
                          disabled={aiPitchMutation.isPending}
                          className="rounded-lg bg-primary px-3 py-1.5 text-xs font-bold text-primary-foreground hover:bg-primary/90 disabled:opacity-50"
                        >
                          {aiPitchMutation.isPending ? 'Generating…' : aiPitch ? 'Refresh draft' : 'Prepare outreach'}
                        </button>
                      </div>
                      {aiPitch && (
                        <div className="space-y-2.5 text-xs">
                          <p><strong className="text-foreground">Why pitch:</strong> <span className="text-muted-foreground">{aiPitch.salesHook}</span></p>
                          <p><strong className="text-foreground">Best service:</strong> <span className="rounded bg-primary/15 px-2 py-0.5 font-semibold text-primary">{aiPitch.recommendedService}</span></p>
                          <p><strong className="text-foreground">Call opener:</strong> <span className="text-muted-foreground">{aiPitch.callOpener}</span></p>
                          <div className="rounded-lg border border-border bg-background/80 p-2.5 space-y-1.5">
                            <p className="font-semibold text-foreground">WhatsApp Message:</p>
                            <p className="whitespace-pre-wrap text-muted-foreground">{aiPitch.whatsappPitch}</p>
                            {activeLead.business.phone && contactReady(activeLead.business) && (
                              <a
                                href={`https://wa.me/${(activeLead.business.contactVerification?.providerPhone || '').replace(/\D/g, '').replace(/^00/, '')}?text=${encodeURIComponent(aiPitch.whatsappPitch)}`}
                                target="_blank"
                                rel="noreferrer"
                                className="inline-flex items-center gap-1 rounded-md bg-emerald-600 px-2.5 py-1 text-[11px] font-bold text-white hover:bg-emerald-700"
                              >
                                <MessageSquare className="h-3 w-3" /> Review in WhatsApp
                              </a>
                            )}
                          </div>
                          <div className="rounded-lg border border-border bg-background/80 p-2.5 space-y-1.5">
                            <p className="font-semibold text-foreground">Email ({aiPitch.emailSubject}):</p>
                            <p className="whitespace-pre-wrap text-muted-foreground">{aiPitch.emailBody}</p>
                            {(activeLead.business.email || activeLead.business.websiteAnalysis?.detectedEmail) && (
                              <a
                                href={`mailto:${activeLead.business.email || activeLead.business.websiteAnalysis?.detectedEmail}?subject=${encodeURIComponent(aiPitch.emailSubject)}&body=${encodeURIComponent(aiPitch.emailBody)}`}
                                className="inline-flex items-center gap-1 rounded-md bg-primary px-2.5 py-1 text-[11px] font-bold text-primary-foreground hover:bg-primary/90"
                              >
                                <Mail className="h-3 w-3" /> Open email draft
                              </a>
                            )}
                          </div>
                        </div>
                      )}
                    </div>

                    {/* Timeline Action Log */}
                    <div className="space-y-3">
                      <h4 className="text-sm font-bold uppercase tracking-wider text-muted-foreground flex items-center space-x-1.5">
                        <Clock className="h-4 w-4 text-primary" />
                        <span>Outreach Activity Timeline</span>
                      </h4>
                      <div className="border border-border rounded-xl divide-y divide-border p-3 max-h-48 overflow-y-auto">
                        {!activeLead.timelines || activeLead.timelines.length === 0 ? (
                          <p className="text-xs text-muted-foreground py-2 text-center">No logs recorded yet.</p>
                        ) : (
                          activeLead.timelines.map((log) => (
                            <div key={log.id} className="py-2.5 flex justify-between items-start text-xs">
                              <div className="space-y-0.5">
                                <span className="font-bold text-primary uppercase tracking-wide text-[9px] bg-primary/10 border border-primary/20 px-1 py-0.2 rounded mr-1">
                                  {log.actionType}
                                </span>
                                <span className="text-foreground font-semibold">{timelineText(log.actionType, log.details)}</span>
                              </div>
                              <span className="text-[10px] text-muted-foreground shrink-0 pl-4">
                                {new Date(log.createdAt).toLocaleDateString()}
                              </span>
                            </div>
                          ))
                        )}
                      </div>
                    </div>
                  </div>

                  {/* Right Column: CRM statuses & settings */}
                  <div className="space-y-6">
                    <h4 className="text-sm font-bold uppercase tracking-wider text-muted-foreground">
                      CRM Outreach Options
                    </h4>

                    {/* Status Dropdown */}
                    <div className="space-y-1">
                      <label className="text-xs font-semibold text-foreground">Pipeline Column</label>
                      <select
                        value={activeLead.status}
                        onChange={(e) => updateStatusMutation.mutate({ id: activeLead.id, status: parseInt(e.target.value) })}
                        className="w-full px-3 py-2 bg-secondary border border-border rounded-xl focus:outline-none text-sm text-foreground"
                      >
                        {columns.map((c) => (
                          <option key={c.id} value={c.id}>
                            {c.label}
                          </option>
                        ))}
                      </select>
                    </div>

                    {/* Assignment Dropdown */}
                    {users && (
                      <div className="space-y-1">
                        <label className="text-xs font-semibold text-foreground">Assignee</label>
                        <select
                          value={activeLead.assignedUserId || ''}
                          onChange={(e) => assignUserMutation.mutate({ id: activeLead.id, assignedUserId: e.target.value || null })}
                          className="w-full px-3 py-2 bg-secondary border border-border rounded-xl focus:outline-none text-sm text-foreground"
                        >
                          <option value="">Unassigned</option>
                          {users.map((u) => (
                            <option key={u.id} value={u.id}>
                              {u.firstName} {u.lastName}
                            </option>
                          ))}
                        </select>
                      </div>
                    )}

                    {/* Reminder input */}
                    <div className="space-y-1">
                      <label className="text-xs font-semibold text-foreground flex items-center space-x-1">
                        <Calendar className="h-4 w-4 text-primary" />
                        <span>Reminder Date</span>
                      </label>
                      <input
                        type="date"
                        value={editingReminder}
                        onChange={(e) => {
                          setEditingReminder(e.target.value);
                          updateReminderMutation.mutate({ id: activeLead.id, reminderDate: e.target.value ? localDateToUtc(e.target.value) : null });
                        }}
                        className="w-full px-3 py-2 bg-secondary border border-border rounded-xl focus:outline-none text-sm text-foreground"
                      />
                    </div>

                    {/* Tags Input */}
                    <div className="space-y-1">
                      <label className="text-xs font-semibold text-foreground flex items-center space-x-1">
                        <Tag className="h-4 w-4 text-primary" />
                        <span>Tags</span>
                      </label>
                      <div className="flex gap-2">
                        <input
                          type="text"
                          value={editingTags}
                          onChange={(e) => setEditingTags(e.target.value)}
                          placeholder="seo;audit;website"
                          className="flex-1 px-3 py-1.5 bg-secondary border border-border rounded-xl focus:outline-none text-xs text-foreground"
                        />
                        <button
                          onClick={() => updateTagsMutation.mutate({ id: activeLead.id, tags: editingTags })}
                          className="px-3 py-1.5 bg-primary text-primary-foreground font-bold rounded-xl text-xs hover:bg-primary/95 transition-all"
                        >
                          Save
                        </button>
                      </div>
                    </div>
                  </div>
                </div>

                {/* Notes box */}
                <div className="space-y-2 pt-6 border-t border-border">
                  <label className="text-sm font-bold uppercase tracking-wider text-muted-foreground flex items-center space-x-1.5">
                    <MessageSquare className="h-4 w-4 text-primary" />
                    <span>CRM Notes Log</span>
                  </label>
                  <textarea
                    value={editingNotes}
                    onChange={(e) => setEditingNotes(e.target.value)}
                    placeholder="Add logs here on cold call results, emails sent, meeting coordinates..."
                    className="w-full p-4 bg-secondary/50 border border-border rounded-xl text-sm focus:outline-none focus:ring-2 focus:ring-primary text-foreground transition-all duration-200"
                    rows={4}
                  />
                  <div className="flex justify-end">
                    <button
                      onClick={() => updateNotesMutation.mutate({ id: activeLead.id, notes: editingNotes })}
                      disabled={updateNotesMutation.isPending}
                      className="px-5 py-2 bg-primary text-primary-foreground font-bold rounded-xl shadow-md hover:bg-primary/95 text-xs transition-all"
                    >
                      Save Notes log
                    </button>
                    <button
                      type="button"
                      onClick={() => aiSummarizeMutation.mutate({ leadId: activeLead.id, notes: editingNotes })}
                      disabled={aiSummarizeMutation.isPending || editingNotes.trim().length < 3}
                      className="ml-2 px-4 py-2 rounded-xl border border-primary/30 bg-primary/10 text-primary font-bold text-xs hover:bg-primary/20 disabled:opacity-40 inline-flex items-center gap-1.5"
                    >
                      <Sparkles className="h-3.5 w-3.5" />
                      {aiSummarizeMutation.isPending ? 'Cleaning…' : 'AI Clean Notes & Next Step'}
                    </button>
                  </div>
                  {aiNoteAdvice && (
                    <div className="rounded-xl border border-primary/20 bg-primary/5 p-3 text-xs space-y-1">
                      <p><strong>Summary:</strong> {aiNoteAdvice.cleanSummary}</p>
                      <p><strong>Suggested stage:</strong> {aiNoteAdvice.suggestedStage}</p>
                      <p><strong>Next action:</strong> {aiNoteAdvice.nextAction}</p>
                    </div>
                  )}
                </div>
              </div>
            </motion.div>
          </div>
        )}
      </AnimatePresence>
      <AddClientModal open={addClientOpen} onClose={() => setAddClientOpen(false)} />
    </div>
  );
};

export default Crm;
