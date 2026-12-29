/// <reference types="node" />
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { runInThisContext } from 'node:vm';
import type { VosRelationship, VosThing } from '@tendril-ui/tendril';
import type { HandedPage, HandedRead } from './handedPage';

interface RecordedWidget {
  title: string;
  type: string;
  worded?: string;
}

interface Recording {
  selections: Record<string, { things: VosThing[]; relationships: VosRelationship[] }>;
  reads: Record<string, string>;
  refusedReads: Record<string, string>;
  pages: {
    pageId: string;
    name: string;
    scopes: { id: string; name: string }[];
    answers: Record<string, { sections: { widgets: RecordedWidget[] }[] }>;
  }[];
}

const repository = join(dirname(fileURLToPath(import.meta.url)), '../../..');
const recording = JSON.parse(readFileSync(join(repository, 'Tests/vos.Pages.Tests/Recorded/catchments.recorded.json'), 'utf8')) as Recording;

export const recordedPage = recording.pages[0];

export const widgetsTheReaderWorded = (scopeId: string | null): RecordedWidget[] =>
  recordedPage.answers[scopeId ?? ''].sections.flatMap((section) => section.widgets);

function readOf(asked: string): HandedRead {
  const [method, path, ...body] = asked.split(' ');
  return { method, path, body: body.length > 0 ? body.join(' ') : null };
}

const onceEach = <T extends { Id: string }>(listed: T[]): T[] => [...new Map(listed.map((one) => [one.Id, one])).values()];

export function handedForTheRecordedPage(scopeIds: (string | null)[], language = 'en'): HandedPage {
  const selected = Object.values(recording.selections);
  return {
    pageId: recordedPage.pageId,
    scopeIds,
    language,
    things: onceEach(selected.flatMap((one) => one.things)),
    relationships: onceEach(selected.flatMap((one) => one.relationships)),
    answers: Object.entries(recording.reads).map(([asked, answer]) => ({ ...readOf(asked), answer })),
    refused: Object.keys(recording.refusedReads).map(readOf),
  };
}

interface PageReader {
  hold(key: string, thingsJson: string, relationshipsJson: string): void;
  release(key: string): void;
  thingsUsed(
    key: string, pageId: string, scopeIdsJson: string, language: string,
    host: { get(path: string): Promise<string>; post(path: string, body: string): Promise<string> },
  ): Promise<string>;
}

runInThisContext(readFileSync(join(repository, 'vos.Pages/reader.bundle.js'), 'utf8'));
const { pageReader } = globalThis as unknown as { pageReader: PageReader };

/** Narrowed as vos.Hypha/Tools/Pages/MyceliumPageReads.cs narrows it, which no compiler checks against this file. */
export async function handedWithOnlyWhatWasUsed(whole: HandedPage): Promise<HandedPage> {
  const answerTo = async (method: string, path: string, body: string | null) => {
    const read = whole.answers.find((one) => one.method === method && one.path === path && one.body === body);
    if (!read) throw new Error(`No answer to ${method} ${path}`);
    return read.answer;
  };
  pageReader.hold('whole', JSON.stringify(whole.things), JSON.stringify(whole.relationships));
  const used = new Set(JSON.parse(await pageReader.thingsUsed('whole', whole.pageId, JSON.stringify(whole.scopeIds), whole.language, {
    get: (path) => answerTo('GET', path, null),
    post: (path, body) => answerTo('POST', path, body),
  })) as string[]);
  pageReader.release('whole');
  return {
    ...whole,
    things: whole.things.filter((thing) => used.has(thing.Id)),
    relationships: whole.relationships.filter((one) => used.has(one.SubjectId) && used.has(one.PredicateId) && used.has(one.TargetId)),
  };
}
