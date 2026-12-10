// Offline experimental baseline. Input is the admin-only /api/prospects/training-data JSON.
// Never changes production scoring. No dependencies or provider calls.
import { readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';

const [input, output] = process.argv.slice(2);
if (!input || !output) throw new Error('Usage: node backend/tools/train-prospects.mjs observations.json model-report.json');
const events = JSON.parse(readFileSync(input, 'utf8'));
const services = ['Website', 'WebsiteRedesign', 'WhatsAppAutomation', 'RestaurantPOS', 'CustomSoftware', 'MobileApp'];
const sigmoid = z => 1 / (1 + Math.exp(-Math.max(-30, Math.min(30, z))));
const predict = (weights, x) => sigmoid(weights[0] + x.reduce((sum, value, i) => sum + value * weights[i + 1], 0));
const report = { version: 'experimental-logistic-v1', createdAt: new Date().toISOString(), active: false, services: {} };
for (const service of services) {
  const grouped = new Map();
  for (const event of events.filter(e => e.service === service).sort((a, b) => a.recordedAt.localeCompare(b.recordedAt))) {
    if (!event.businessId || !Array.isArray(event.features) || event.features.length !== 4 || !event.features.every(n => n === 0 || n === 1)) continue;
    const row = grouped.get(event.businessId) ?? { businessId: event.businessId, features: event.features, label: null };
    // Use earliest recorded features and latest terminal outcome per business/service.
    if (event.outcome === 'Won' || event.outcome === 'Lost') row.label = event.outcome === 'Won' ? 1 : 0;
    grouped.set(event.businessId, row);
  }
  const rows = [...grouped.values()].filter(r => r.label !== null);
  const bucket = row => createHash('sha256').update(row.businessId).digest()[0] < 51;
  const train = rows.filter(r => !bucket(r)), test = rows.filter(bucket);
  const counts = data => [data.filter(r => r.label === 0).length, data.filter(r => r.label === 1).length];
  if (rows.length < 200 || counts(train).some(n => n < 20) || counts(test).some(n => n < 10)) {
    report.services[service] = { status: 'insufficient_data', labeledBusinesses: rows.length, trainClasses: counts(train), testClasses: counts(test), requirement: '200 distinct labeled businesses; training >=20 and holdout >=10 per class. This is a minimum gate, not proof of model quality.' };
    continue;
  }
  const weights = [0, 0, 0, 0, 0];
  for (let epoch = 0; epoch < 1500; epoch++) {
    const gradient = [0, 0, 0, 0, 0];
    for (const row of train) {
      const error = predict(weights, row.features) - row.label;
      [1, ...row.features].forEach((value, i) => { gradient[i] += error * value; });
    }
    weights.forEach((value, i) => { weights[i] -= 0.1 * (gradient[i] / train.length + (i ? 0.01 * value : 0)); });
  }
  const prevalence = train.reduce((sum, r) => sum + r.label, 0) / train.length;
  const ranked = test.map(r => ({ ...r, prediction: predict(weights, r.features) })).sort((a, b) => b.prediction - a.prediction);
  const top = ranked.slice(0, Math.max(1, Math.ceil(ranked.length * 0.2)));
  report.services[service] = { status: 'experimental_only', weights, trainCount: train.length, holdoutCount: test.length,
    brierScore: ranked.reduce((sum, r) => sum + (r.prediction - r.label) ** 2, 0) / ranked.length,
    baselineBrierScore: ranked.reduce((sum, r) => sum + (prevalence - r.label) ** 2, 0) / ranked.length,
    precisionTop20Percent: top.reduce((sum, r) => sum + r.label, 0) / top.length,
    holdoutWinRate: ranked.reduce((sum, r) => sum + r.label, 0) / ranked.length,
    limitation: 'Business-separated holdout; observational sales selection bias remains. Validate on a future campaign before adoption. Predictions are not calibrated purchase probabilities.' };
}
writeFileSync(output, JSON.stringify(report, null, 2), { flag: 'wx' });
console.log('Experimental report created. Live scoring unchanged.');
