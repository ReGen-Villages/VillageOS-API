import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { VosRelationship, VosThing } from '@tendril-ui/tendril';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import type { AnsweredNames, FindingsAnswer } from '../publicPages/answeredFindings';
import { afterReadingAgain } from './drawnFindings';
import { readPageFindings } from './pageFindings';

const fetchMock = vi.fn();
const SESSION = { emailAddress: 'ana.ferreira@example.pt' } as Parameters<typeof readPageFindings>[1];

const thing = (Id: string, Properties: Record<string, unknown> = {}): VosThing => ({ Id, Name: Id, Properties });
const edge = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId} ${TargetId}`, Name: '', SubjectId, PredicateId, TargetId, Properties: {} });

const WORDS = JSON.stringify({ en: 'depth of the reservoir', nl: 'diepte van het reservoir' });
const NAMES: AnsweredNames = {
  things: [thing('depth name', { wording: { typeInfo: 'vos.String', value: WORDS } })],
  relationships: [edge('depth name', 'restsOn', 'reservoir report')],
};
const MARK = edge('depth name', 'adjustableBy', 'submitter');
const MARK_OF_A_NAME_THE_PAGE_DOES_NOT_USE = edge('tilt name', 'adjustableBy', 'submitter');

const answer = (over: Partial<FindingsAnswer>): FindingsAnswer => ({
  specification: '{"title":"Village","sections":[]}', scopeId: 'site', things: [thing('site'), thing('submitter')],
  relationships: [MARK], ranges: {}, awaitsDiscovery: false, discoveryStopped: false, ...over,
});

const answering = (...answers: FindingsAnswer[]) => {
  for (const each of answers)
    fetchMock.mockResolvedValueOnce({ ok: true, headers: new Headers(), json: () => Promise.resolve(each) });
};
const read = (held?: AnsweredNames) =>
  readPageFindings(LAND_INTAKE_ROLE.SubmitterProVillagePage, SESSION, 'reference', { current: 'ticket' }, held);
const asked = (call: number) => JSON.parse(fetchMock.mock.calls[call][1].body) as Record<string, unknown>;

beforeEach(() => {
  fetchMock.mockReset();
  (import.meta.env as Record<string, string>).VITE_INTAKE_URL = 'http://localhost:6200';
  vi.stubGlobal('fetch', fetchMock);
});

describe('the names of the inputs a page sets', () => {
  it('are asked for once, and a later read says that the page holds them', async () => {
    answering(answer({ names: NAMES }), answer({ names: null }));

    const opened = await read();
    await read(opened.names);

    expect(asked(0)).not.toHaveProperty('namesHeld');
    expect(asked(1)).toMatchObject({ namesHeld: true });
  });

  it('are in the model the page draws from after either read, with their words in every language', async () => {
    answering(answer({ names: NAMES }), answer({ names: null }));

    const opened = await read();
    const later = await read(opened.names);

    for (const { findings } of [opened, later]) expect(findings.index.byId.get('depth name')?.Properties?.wording).toBe(WORDS);
    expect(later.names).toEqual(NAMES);
  });

  it('leave a study that did not change as it is drawn, though a later read also marks inputs the page does not use', async () => {
    answering(answer({ names: NAMES }), answer({ names: null, relationships: [MARK_OF_A_NAME_THE_PAGE_DOES_NOT_USE, MARK] }));

    const opened = await read();

    expect(afterReadingAgain(opened, await read(opened.names))).toBe(opened);
  });

  it('are said to be held by no page that was sent none', async () => {
    answering(answer({}), answer({}));

    const opened = await read();
    await read(opened.names);

    expect(asked(1)).not.toHaveProperty('namesHeld');
  });
});
