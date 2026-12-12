import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { reportCounts } from './coverage-report.mjs';

const readerHost = path.join(path.dirname(fileURLToPath(import.meta.url)), 'readerHost.ts');

function countsOfOneEngine(timesTheThirdLineRan) {
  return {
    [readerHost]: {
      path: readerHost,
      statementMap: {
        0: { start: { line: 3, column: 0 }, end: { line: 3, column: 12 } },
        1: { start: { line: 5, column: 0 }, end: { line: 5, column: 12 } },
      },
      fnMap: {},
      branchMap: {},
      s: { 0: timesTheThirdLineRan, 1: 0 },
      f: {},
      b: {},
    },
  };
}

test("each engine's counts are added up line by line under the reader host's path in the repository", () => {
  const counts = mkdtempSync(path.join(tmpdir(), 'reader-counts-'));
  const report = mkdtempSync(path.join(tmpdir(), 'reader-report-'));
  try {
    writeFileSync(path.join(counts, 'first.json'), JSON.stringify(countsOfOneEngine(1)));
    writeFileSync(path.join(counts, 'second.json'), JSON.stringify(countsOfOneEngine(2)));

    reportCounts(counts, report);

    const cobertura = readFileSync(path.join(report, 'coverage.cobertura.xml'), 'utf8');
    assert.match(cobertura, /filename="vos\.Pages\/bundle\/readerHost\.ts"/);
    assert.match(cobertura, /<line number="3" hits="3"/);
    assert.match(cobertura, /<line number="5" hits="0"/);
  } finally {
    rmSync(counts, { recursive: true });
    rmSync(report, { recursive: true });
  }
});
