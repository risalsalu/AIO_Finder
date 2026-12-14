import test from 'node:test';
import assert from 'node:assert/strict';
import { toLocalDateTime, localDateToUtc } from '../src/lib/dates.ts';

test('reminder editing preserves the local clock and round-trips the saved instant', () => {
  const saved = new Date(2026, 11, 13, 9, 30).toISOString();
  assert.equal(toLocalDateTime(saved), '2026-12-13T09:30');
  assert.equal(new Date(toLocalDateTime(saved)).toISOString(), saved);
});

test('date-only reminders save local midnight and return to the selected calendar date', () => {
  assert.equal(toLocalDateTime(localDateToUtc('2026-12-13')), '2026-12-13T00:00');
  assert.equal(toLocalDateTime(undefined), '');
  assert.equal(toLocalDateTime('invalid'), '');
});
