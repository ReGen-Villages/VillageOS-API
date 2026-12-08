import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import vm from 'node:vm';

const here = path.dirname(fileURLToPath(import.meta.url));

test("a counting build counts the reader host's lines and none of Tendril's", () => {
  const folder = mkdtempSync(path.join(tmpdir(), 'reader-counting-'));
  try {
    const counting = path.join(folder, 'reader.counting.js');
    execFileSync(process.execPath, [path.join(here, 'build.mjs'), '--counting', counting]);

    const engine = {};
    vm.runInNewContext(readFileSync(counting, 'utf8'), engine);

    const counted = Object.keys(engine.__coverage__);
    assert.equal(counted.length, 1);
    assert.ok(counted[0].endsWith(path.join('vos.Pages', 'bundle', 'readerHost.ts')), counted[0]);
  } finally {
    rmSync(folder, { recursive: true });
  }
});
