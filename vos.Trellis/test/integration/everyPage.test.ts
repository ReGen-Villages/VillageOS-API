import { describe, it, expect } from 'vitest';
import { readFileSync } from 'node:fs';
import { runInThisContext } from 'node:vm';
import { fileURLToPath } from 'node:url';
import { BASE_LANGUAGE, DASHBOARD_SPECIFICATION_PROPERTY, type VosRelationship, type VosThing } from '@tendril-ui/tendril';
import { BASE_URL, signInToEveryModel } from './signIn';

// The pages are checked by the reader bundle the C# side runs, so each is judged as a page sent through the MCP server is.
// Needs a broker serving at least one model that holds a page; run with `npm run test:integration`.

interface Host {
  get(path: string): Promise<string>;
  post(path: string, bodyJson: string): Promise<string>;
}

interface PageReader {
  hold(key: string, thingsJson: string, relationshipsJson: string): void;
  release(key: string): void;
  listPages(key: string, language: string): string;
  checkDescription(key: string, nameAsked: string | null, descriptionJson: string, replaces: string | null, language: string, host: Host): Promise<string>;
}

interface ListedPage {
  id: string;
  name: string;
  readable: boolean;
}

interface Checked {
  refusals: { code: string }[];
}

interface DeclaredPage {
  name: string;
  specification: unknown;
}

const READER_BUNDLE = fileURLToPath(new URL('../../../vos.Pages/reader.bundle.js', import.meta.url));

function loadedReader(): PageReader {
  runInThisContext(readFileSync(READER_BUNDLE, 'utf8'), { filename: READER_BUNDLE });
  return (globalThis as { pageReader?: PageReader }).pageReader!;
}

function hostSignedInWith(token: string): Host {
  const answered = async (path: string, init: RequestInit = {}) => {
    const response = await fetch(`${BASE_URL}${path}`, {
      ...init,
      headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` },
    });
    if (!response.ok) throw new Error(`${path} answered ${response.status}: ${await response.text()}`);
    return response.text();
  };
  return {
    get: (path) => answered(path),
    post: (path, bodyJson) => answered(path, { method: 'POST', body: bodyJson }),
  };
}

async function wholeModel(host: Host, token: string): Promise<{ things: VosThing[]; relationships: VosRelationship[] }> {
  const opened = JSON.parse(await host.post('/api/subscriptions', JSON.stringify({ all: true }))) as {
    subscriptionId: string;
    snapshot: { things: VosThing[]; relationships: VosRelationship[] };
  };
  await fetch(`${BASE_URL}/api/subscriptions/${opened.subscriptionId}`, { method: 'DELETE', headers: { Authorization: `Bearer ${token}` } });
  return opened.snapshot;
}

function specificationTextOf(thing: VosThing | undefined): string | undefined {
  const raw = thing?.Properties?.[DASHBOARD_SPECIFICATION_PROPERTY];
  const value = raw && typeof raw === 'object' && 'value' in raw ? (raw as { value: unknown }).value : raw;
  return typeof value === 'string' ? value : undefined;
}

describe('every page a served model holds, and every page the platform declares', () => {
  it('passes the design check that a page sent to be published must pass', async () => {
    const reader = loadedReader();
    const failures: string[] = [];
    let pagesChecked = 0;

    for (const { modelName, token } of await signInToEveryModel()) {
      const host = hostSignedInWith(token);
      const { things, relationships } = await wholeModel(host, token);
      const declared = JSON.parse(await host.get('/api/mycelium/pages')) as DeclaredPage[];
      reader.hold(modelName, JSON.stringify(things), JSON.stringify(relationships));
      const checkPage = async (pageName: string, specification: string, asked: string | null, replaces: string | null) => {
        try {
          const checked = JSON.parse(await reader.checkDescription(modelName, asked, specification, replaces, BASE_LANGUAGE, host)) as Checked;
          // Publishing may not replace a page the seed published, so that refusal says nothing about the page itself.
          const refusals = checked.refusals.filter((refusal) => replaces === null || refusal.code !== 'replacesAPageTheSeedPublished');
          if (refusals.length > 0)
            failures.push(`${modelName}: ${pageName}: ${refusals.map((refusal) => refusal.code).join(', ')}`);
        } catch (unchecked) {
          failures.push(`${modelName}: ${pageName}: not checked: ${unchecked instanceof Error ? unchecked.message : String(unchecked)}`);
        }
      };
      try {
        for (const page of JSON.parse(reader.listPages(modelName, BASE_LANGUAGE)) as ListedPage[]) {
          pagesChecked++;
          const specification = specificationTextOf(things.find((thing) => thing.Id === page.id));
          if (page.readable && specification !== undefined) await checkPage(page.name, specification, null, page.id);
          else failures.push(`${modelName}: ${page.name}: its specification cannot be read`);
        }
        for (const page of declared) {
          pagesChecked++;
          const specification = typeof page.specification === 'string' ? page.specification : JSON.stringify(page.specification);
          await checkPage(page.name, specification, page.name, null);
        }
      } finally {
        reader.release(modelName);
      }
    }

    expect(pagesChecked, 'No served model holds a page, so nothing was checked').toBeGreaterThan(0);
    expect(failures).toEqual([]);
  });
});
