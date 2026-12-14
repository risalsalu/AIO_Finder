import { opportunityScoreText, isPotentialOpportunity } from './opportunity.ts';
export const serviceLabels: Record<string, string> = {
  Any: 'Best service match', Website: 'Website development', WebsiteRedesign: 'Website redesign',
  WhatsAppAutomation: 'WhatsApp automation', RestaurantPOS: 'Restaurant POS', CustomSoftware: 'Custom software', MobileApp: 'Mobile application',
};
export const stageLabels = ['Unknown', 'New', 'Contacted', 'Follow up', 'Meeting scheduled', 'Proposal sent', 'Negotiation', 'Won', 'Lost'];

export interface Opportunity { service: string; score: number; confidence: string; evidence: string[]; nextQuestion: string }
export interface RankedListing {
  business: { id: string; name: string; category?: string; city?: string; address?: string; phone?: string; email?: string; website?: string; distance?: number };
  source: { provider: string; url: string; observedAt?: string; fromCache: boolean };
  opportunities: Opportunity[]; recommended: Opportunity; existingLeadId?: string; hasContact: boolean;
}
export interface DiscoveryResult { runId?: string; total: number; limited?: boolean; fromCache?: boolean; observedAt?: string; notice: string; items: RankedListing[] }

function csvCell(value: unknown): string {
  let text = String(value ?? '');
  // Prevent provider-controlled values from becoming spreadsheet formulas.
  if (/^[\s]*[=+\-@]/.test(text)) text = "'" + text;
  return '"' + text.replaceAll('"', '""') + '"';
}
export function discoveryCsv(rows: RankedListing[]): string {
  return [
    ['Business', 'Category', 'City', 'Phone', 'Email', 'Website', 'Service', 'Priority', 'Confidence', 'Evidence', 'Provider', 'Source', 'Observed at'],
    ...rows.map(r => [r.business.name, r.business.category, r.business.city, r.business.phone, r.business.email,
      r.business.website, serviceLabels[r.recommended.service], opportunityScoreText(r.recommended), isPotentialOpportunity(r.recommended) ? 'Needs verification' : r.recommended.confidence,
      r.recommended.evidence.join(' | '), r.source.provider, r.source.url, r.source.observedAt ?? 'Unknown']),
  ].map(row => row.map(csvCell).join(',')).join('\r\n');
}
export function timelineText(action: string, details: string): string {
  if (action !== 'DiscoveryImportedV1' && action !== 'SalesObservationV1') return details;
  try {
    const record = JSON.parse(details);
    const service = record.Service ?? record.service;
    const evidence = record.Evidence ?? record.evidence;
    const outcome = record.Outcome ?? record.outcome;
    return `${serviceLabels[service] ?? service ?? 'Service'} · ${outcome ?? 'Imported potential fit'}: ${Array.isArray(evidence) ? evidence.join(' ') : evidence ?? ''}`;
  } catch { return details; }
}
export function apiError(error: unknown): string {
  const response = (error as { response?: { status?: number; data?: { message?: string } | string } })?.response;
  if (response?.status === 429) return 'Search limit reached. Wait a minute before trying again.';
  const data = response?.data;
  if (typeof data === 'string' && data.length < 500) return data;
  if (data && typeof data === 'object' && typeof data.message === 'string') return data.message;
  return 'The request could not be completed. Please try again.';
}
