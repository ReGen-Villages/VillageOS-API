import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const committed = path.resolve(here, '../page-view.html');

const check = (file) => spawnSync(process.execPath, [path.join(here, 'buildPageView.mjs'), '--check', file], { encoding: 'utf8' });

test('the committed view is what its sources build to', () => {
  const checked = check(committed);

  assert.equal(checked.status, 0, checked.stderr);
});

test('a view that differs from what its sources build to fails the check, which names the command that rebuilds it', () => {
  const folder = mkdtempSync(path.join(tmpdir(), 'page-view-'));
  try {
    const changed = path.join(folder, 'page-view.html');
    writeFileSync(changed, `${readFileSync(committed, 'utf8')}\n<!-- changed -->`);

    const checked = check(changed);

    assert.equal(checked.status, 1);
    assert.match(checked.stderr, /node vos\.Pages\/bundle\/buildPageView\.mjs/);
  } finally {
    rmSync(folder, { recursive: true });
  }
});

test('the view is one page that loads nothing from another file or address', () => {
  const view = readFileSync(committed, 'utf8');

  assert.match(view, /^<!doctype html>/i);
  assert.doesNotMatch(view, /<script[^>]*\ssrc=/i);
  assert.doesNotMatch(view, /<link[^>]*\shref=/i);
  assert.doesNotMatch(view, /@import|url\(\s*["']?https?:/i);
});
