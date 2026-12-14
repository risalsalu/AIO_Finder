import test from 'node:test';
import assert from 'node:assert/strict';
import { proposalHtml } from '../src/lib/proposals.ts';

test('downloaded proposals escape provider names and editable draft markup', () => {
  const html = proposalHtml('Neoriz Solutions', '<img src=x onerror=alert(1)>', '</pre><script>alert(1)</script>\nINR 12000');
  assert.ok(html.includes('Neoriz Solutions'));
  assert.ok(html.includes('INR 12000'));
  assert.ok(html.includes('&lt;script&gt;'));
  assert.ok(!html.includes('<script>'));
  assert.ok(!html.includes('<img src=x'));
  assert.ok(html.includes('DRAFT · FOR REVIEW'));
});
