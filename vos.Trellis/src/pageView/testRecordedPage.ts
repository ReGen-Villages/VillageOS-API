/// <reference types="node" />
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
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
    thingsUsed: Record<string, string[]>;
  }[];
}

const recording = JSON.parse(
  readFileSync(join(dirname(fileURLToPath(import.meta.url)), '../../../Tests/vos.Pages.Tests/Recorded/catchments.recorded.json'), 'utf8'),
) as Recording;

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

/** Narrowed as vos.Hypha/Tools/Pages/MyceliumPageReads.cs narrows it, which no compiler checks against this file. */
export function handedWithOnlyWhatWasUsed(scopeId: string | null): HandedPage {
  const whole = handedForTheRecordedPage([scopeId]);
  const used = new Set(recordedPage.thingsUsed[scopeId ?? '']);
  return {
    ...whole,
    things: whole.things.filter((thing) => used.has(thing.Id)),
    relationships: whole.relationships.filter((one) => used.has(one.SubjectId) && used.has(one.PredicateId) && used.has(one.TargetId)),
  };
}
