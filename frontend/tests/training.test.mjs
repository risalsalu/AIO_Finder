import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
const root = new URL('../', import.meta.url);
const guide = JSON.parse(fs.readFileSync(new URL('src/content/training-guide.json', root), 'utf8').replace(/^\uFEFF/, ''));
test('training modules have every company screenshot and real PNG assets', () => {
  assert.equal(fs.existsSync(new URL('public/training', root)), false, 'Page route must not collide with a static directory');
  assert.equal(guide.modules.length, 17);
  assert.equal(guide.captures.length, 49);
  for (const company of ['neoriz', 'emblingo']) {
    for (const module of guide.modules) {
      assert.ok(module.steps.length >= 3);
      assert.ok(module.samples[company]);
      for (const key of module.keys) {
        const shots = guide.captures.filter(s => s.company === company && s.key === key);
        assert.equal(shots.length, 1, company + ': ' + module.name + '/' + key);
        const bytes = fs.readFileSync(new URL('public/training-assets/screenshots/' + shots[0].file, root));
        assert.deepEqual([...bytes.subarray(0, 8)], [137,80,78,71,13,10,26,10]);
      }
    }
  }
});
test('training downloads are synthetic and proposal branding is correct', () => {
  const examples = JSON.parse(fs.readFileSync(new URL('public/training-assets/test-data.json', root), 'utf8').replace(/^\uFEFF/, ''));
  assert.equal(examples.synthetic, true);
  assert.equal(examples.productionImported, false);
  assert.equal(examples.records.length, 6);
  assert.equal(guide.tasks.length, 14);
  assert.ok(fs.statSync(new URL('public/training-assets/test-data.csv', root)).size > 100);
  for (const [company, name] of [['neoriz','Neoriz Solutions'],['emblingo','Emblingo Technologies']]) {
    const proposal = fs.readFileSync(new URL('public/training-assets/' + company + '-test-proposal.html', root), 'utf8');
    assert.ok(proposal.includes(name));
    assert.ok(proposal.includes('TEST'));
  }
});
