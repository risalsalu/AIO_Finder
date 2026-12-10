import { test } from 'node:test';
import assert from 'node:assert/strict';
import { escapeHtml, safeHttpUrl } from '../src/lib/html.ts';

test('provider markup and attribute delimiters are escaped', () => {
  assert.equal(escapeHtml('<img src=x onerror="alert(1)"> & \'quoted\''),
    '&lt;img src=x onerror=&quot;alert(1)&quot;&gt; &amp; &#39;quoted&#39;');
  assert.equal(escapeHtml(null), '');
});

test('provider links allow only absolute HTTP and HTTPS URLs', () => {
  for (const url of ['javascript:alert(1)', 'data:text/html,test', 'file:///C:/secret', '//example.com', 'not a URL']) {
    assert.equal(safeHttpUrl(url), '');
  }
  assert.equal(safeHttpUrl('https://example.com/contact'), 'https://example.com/contact');
  assert.equal(safeHttpUrl('http://example.com'), 'http://example.com/');
});
