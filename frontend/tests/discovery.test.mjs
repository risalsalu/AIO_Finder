import test from 'node:test';
import assert from 'node:assert/strict';
import { discoveryCsv, timelineText } from '../src/lib/discovery.ts';

test('discovery export quotes provider data and neutralizes spreadsheet formulas', () => {
  const csv = discoveryCsv([{ business: { name: '=HYPERLINK("bad")', phone: '+919999999999', city: 'Kochi, Kerala' }, recommended: { service: 'Website', score: 45, confidence: 'Low', evidence: ['No recorded website\nNeeds qualification'] }, source: { provider: 'OpenStreetMap', url: 'https://www.openstreetmap.org/node/1' } }]);
  assert.ok(csv.includes('"\'=HYPERLINK(""bad"")"'));
  assert.ok(csv.includes('"\'+919999999999"'));
  assert.ok(csv.includes('"Kochi, Kerala"'));
  assert.ok(csv.includes('No recorded website\nNeeds qualification'));
});
test('activity displays structured import evidence without mislabeling it as qualification', () => {
  const text = timelineText('DiscoveryImportedV1', JSON.stringify({ Service: 'Website', Evidence: ['Missing recorded website', 'Confirm with owner'] }));
  assert.match(text, /Imported potential fit/);
  assert.match(text, /Confirm with owner/);
  assert.equal(timelineText('DiscoveryImportedV1', '{broken'), '{broken');
  assert.equal(timelineText('NoteAdded', 'Human-readable note'), 'Human-readable note');
});
