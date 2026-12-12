import { createRequire } from 'node:module';
import { readFileSync, readdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const here = path.dirname(fileURLToPath(import.meta.url));
const repository = path.resolve(here, '../..');
const fromTendril = createRequire(path.join(repository, 'vos.Tendril', 'package.json'));
const { createCoverageMap } = fromTendril('istanbul-lib-coverage');
const { createContext } = fromTendril('istanbul-lib-report');
const reports = fromTendril('istanbul-reports');

export function reportCounts(countsFolder, reportFolder) {
  const counted = createCoverageMap({});
  for (const file of readdirSync(countsFolder).filter((name) => name.endsWith('.json'))) {
    counted.merge(JSON.parse(readFileSync(path.join(countsFolder, file), 'utf8')));
  }
  const context = createContext({ dir: reportFolder, coverageMap: counted });
  reports.create('cobertura', { file: 'coverage.cobertura.xml', projectRoot: repository }).execute(context);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const [countsFolder, reportFolder] = process.argv.slice(2);
  reportCounts(countsFolder, reportFolder);
}
