export const potentialOpportunityLabel = 'Potential opportunity — needs verification';
export const isPotentialOpportunity = (o: { service: string; score: number; confidence: string }) =>
  o.service === 'Website' && o.score === 45 && o.confidence.toLowerCase() === 'low';
export const opportunityScoreText = (o: { service: string; score: number; confidence: string }) =>
  isPotentialOpportunity(o) ? potentialOpportunityLabel : `${o.score}/100`;
