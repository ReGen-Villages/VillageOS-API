import {
  thingsInStatePath,
  type ModelReads,
  type VosRelationship,
  type VosThing,
} from '@tendril-ui/tendril';

export interface HandedRead {
  method: string;
  path: string;
  body: string | null;
}

/** What the assistant server hands over, named as in vos.Hypha/Tools/Pages/HandedPage.cs, which no compiler checks against this file. */
export interface HandedPage {
  pageId: string;
  scopeIds: (string | null)[];
  language: string;
  things: VosThing[];
  relationships: VosRelationship[];
  answers: (HandedRead & { answer: string })[];
  refused: HandedRead[];
}

const questionOf = ({ method, path, body }: HandedRead): string => `${method} ${path} ${body ?? ''}`;

/** Each question must be written as the page reader writes it in vos.Pages/bundle/readerHost.ts, or its handed answer is not found. */
export function readsFrom(handed: HandedPage, tellOfAnUnansweredRead?: (path: string) => void): ModelReads {
  const answers = new Map(handed.answers.map((read) => [questionOf(read), read.answer]));
  const refused = new Set(handed.refused.map(questionOf));

  const answerTo = async <Answer>(read: HandedRead): Promise<Answer> => {
    const question = questionOf(read);
    const answer = answers.get(question);
    if (answer !== undefined) return JSON.parse(answer) as Answer;
    if (!refused.has(question)) tellOfAnUnansweredRead?.(read.path);
    // Without a message, because a card shows a failure's message in place of its own sentence.
    throw new Error();
  };
  const got = <Answer>(path: string) => answerTo<Answer>({ method: 'GET', path, body: null });
  const posted = <Answer>(path: string, body: unknown) => answerTo<Answer>({ method: 'POST', path, body: JSON.stringify(body ?? {}) });

  return {
    thingsInState: (state, narrowing) => got(thingsInStatePath(state, narrowing)),
    thingRanges: (thingId) => got<Awaited<ReturnType<ModelReads['thingRanges']>>>(`/api/things/${thingId}/ranges`).catch(() => null),
    aggregate: (query) => posted('/api/temporal/aggregate', query),
    reduce: (query) => posted('/api/temporal/reduce', query),
    fromService: (endpoint, body) => posted(endpoint, body),
  };
}
