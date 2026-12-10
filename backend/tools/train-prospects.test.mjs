import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, writeFileSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { execFileSync } from 'node:child_process';

test('trainer refuses empty data and only produces experimental models with adequate labels', () => {
  const dir = mkdtempSync(join(tmpdir(), 'aio-training-test-'));
  try {
    const input = join(dir, 'input.json'); const output = join(dir, 'empty.json');
    writeFileSync(input, '[]');
    execFileSync(process.execPath, ['backend/tools/train-prospects.mjs', input, output]);
    const empty = JSON.parse(readFileSync(output));
    assert.equal(empty.active, false);
    assert.ok(Object.values(empty.services).every(s => s.status === 'insufficient_data'));
    // Synthetic fixtures only validate the training mechanics, never real effectiveness.
    writeFileSync(input, JSON.stringify(Array.from({ length: 1000 }, (_, i) => ({ businessId: `synthetic-${i}`, service: 'Website', outcome: i % 2 ? 'Won' : 'Lost', features: [i % 2, 1, 0, 0], recordedAt: '2026-01-01T00:00:00Z' }))));
    const trained = join(dir, 'synthetic.json');
    execFileSync(process.execPath, ['backend/tools/train-prospects.mjs', input, trained]);
    const model = JSON.parse(readFileSync(trained));
    assert.equal(model.active, false);
    assert.equal(model.services.Website.status, 'experimental_only');
    assert.ok(Number.isFinite(model.services.Website.brierScore));
    assert.ok(model.services.Website.brierScore < model.services.Website.baselineBrierScore);
    assert.equal(model.services.RestaurantPOS.status, 'insufficient_data');
  } finally { rmSync(dir, { recursive: true, force: true }); }
});
