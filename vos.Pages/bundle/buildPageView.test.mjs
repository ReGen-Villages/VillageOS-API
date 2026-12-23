import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

test('the built view is one page that loads nothing from another file or address', () => {
  const view = readFileSync(new URL('../page-view.html', import.meta.url), 'utf8');

  assert.match(view, /^<!doctype html>/i);
  assert.match(view, /<script type="module">/);
  assert.match(view, /<style>/);
  assert.doesNotMatch(view, /<script[^>]*\ssrc=/i);
  assert.doesNotMatch(view, /<link[^>]*\shref=/i);
  assert.doesNotMatch(view, /@import|url\(\s*["']?https?:/i);
});
