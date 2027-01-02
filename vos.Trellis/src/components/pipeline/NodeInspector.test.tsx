import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import { NodeInspector } from './NodeInspector';
import type { ChoiceExplanations } from './ChoiceExplanations';
import type { PipelineNodeData } from './PipelineNodeView';
import type { VosThing } from '@tendril-ui/tendril';
import type { ChoiceTexts, PortInformation } from '../../pipeline/model';

const port = (portId: string, portName: string, direction: 'in' | 'out') =>
  ({ portId, portName, direction, type: 'any', required: false });

const thing = (Id: string, Name: string): VosThing => ({ Id, Name, Properties: {} });
const nearest = thing('s1', 'Nearest first');
const cheapest = thing('s2', 'Cheapest first');
const site = thing('site', 'North field');
const names = new Map([nearest, cheapest, site].map((t) => [t.Id, t.Name]));
const SEARCH_THE_OFFERED_KINDS = 'Search every Thing of the kinds the ports offer, not only what they offer';

const NO_WAIT_CHOICES = { states: [], predicatesFrom: () => [] };
const NO_RELATE_CHOICES = { predicates: [], readingOf: (id: string) => ({ name: id }) };
const NO_EXPLANATIONS: ChoiceExplanations = { service: {}, textsOf: () => ({}), appliesTo: {} };

function inspect(nodeId: string, data: PipelineNodeData, handlers: Partial<Parameters<typeof NodeInspector>[0]> = {}) {
  render(<NodeInspector nodeId={nodeId} data={data} wiredInputs={new Set()}
    offeredByPort={{}} widerList={[nearest, cheapest, site]} onWiden={vi.fn()} nameOf={(id) => names.get(id) ?? id}
    standsForOptions={[]} onSetStandsFor={vi.fn()}
    onSetPorts={vi.fn()} onSetBinding={vi.fn()} onSetChosen={vi.fn()} onSetChoices={vi.fn()} onSetRule={vi.fn()}
    waitChoices={NO_WAIT_CHOICES} onSetWait={vi.fn()} relateChoices={NO_RELATE_CHOICES} onSetRetry={vi.fn()} onSetItemSettings={vi.fn()} onRemoveFixedValue={vi.fn()} outsideEditorLinksOf={() => []}
    explanations={NO_EXPLANATIONS} onClose={vi.fn()} {...handlers} />);
}

const passing = (prefix: string, portName: string) =>
  [{ ...port(`${prefix}.in`, portName, 'in'), required: true }, port(`${prefix}.out`, portName, 'out')];

const decide = (changes: Partial<PipelineNodeData> = {}): PipelineNodeData =>
  ({ label: 'Decide', ports: [port('decide.strategy', 'strategy', 'in'), port('decide.limit', 'limit', 'in')], ...changes });
const offering = { offeredByPort: { 'decide.strategy': [nearest, cheapest], 'decide.limit': [] } };
const listedNames = () => screen.queryAllByRole('button').map((button) => button.textContent ?? '');

describe('NodeInspector', () => {
  it('shows an input a wire fills as wired, found by the port identifier the wire reaches', () => {
    const data = { label: 'Merge', ports: [port('merge.in.text', 'text', 'in'), port('merge.in.count', 'count', 'in')] };

    inspect('merge', data, { wiredInputs: new Set(['merge.in.text']) });

    expect(screen.getAllByText('wired')).toHaveLength(1);
    expect(screen.getByText('text').parentElement).toHaveTextContent('wired');
    expect(screen.getByText('count').parentElement).not.toHaveTextContent('wired');
  });

  it('adds a boundary port under an identifier of its own', () => {
    const onSetPorts = vi.fn();
    const data = { label: 'Start', kind: 'input' as const, ports: [port('start.out.seed', 'seed', 'out')] };

    inspect('start', data, { onSetPorts });
    fireEvent.click(screen.getByText('+ add port'));

    const [, ports] = onSetPorts.mock.calls[0];
    expect(ports).toHaveLength(2);
    expect(ports[1].portId).toEqual(expect.any(String));
    expect(ports[1].portId).not.toBe('start.out.seed');
  });

  it('starts a new Output rule as no fail reaching the node, for the person to edit', () => {
    const onSetRule = vi.fn();

    inspect('end', { label: 'Finish', kind: 'output', ports: [] }, { onSetRule });
    expect(screen.getByText(/the run fails if a fail wire reaches this node/)).toBeInTheDocument();
    fireEvent.click(screen.getByText('+ add rule'));

    expect(onSetRule).toHaveBeenCalledWith('end', '$count(failures) = 0');
  });

  it('shows the Output rule, edits it and takes it away', () => {
    const onSetRule = vi.fn();

    inspect('end', { label: 'Finish', kind: 'output', ports: [], rule: '$count(failures) < 2' }, { onSetRule });
    const rule = screen.getByLabelText('Output rule');
    expect(rule).toHaveValue('$count(failures) < 2');
    fireEvent.change(rule, { target: { value: '$count(failures) < 3' } });
    fireEvent.click(screen.getByText('remove rule'));

    expect(onSetRule).toHaveBeenNthCalledWith(1, 'end', '$count(failures) < 3');
    expect(onSetRule).toHaveBeenNthCalledWith(2, 'end', undefined);
  });

  it.each([
    ['tell', 'Tells'],
    ['followOn', 'Starts'],
  ] as const)('shows what a %s node stands for among those it may, and chooses another', (kind, label) => {
    const onSetStandsFor = vi.fn();
    const options = [{ id: 'office', name: 'Reporting office' }, { id: 'depot', name: 'Depot' }];

    inspect('node', { label: 'Hand on', kind, ports: passing('a', 'payload'), standsForId: 'office' }, { standsForOptions: options, onSetStandsFor });
    const standsFor = screen.getByLabelText(label);
    expect(standsFor).toHaveValue('office');
    expect([...standsFor.querySelectorAll('option')].map((option) => option.textContent)).toEqual(['Reporting office', 'Depot']);
    fireEvent.change(standsFor, { target: { value: 'depot' } });

    expect(onSetStandsFor).toHaveBeenCalledWith('node', 'depot');
  });

  it('still names what a node stands for once it is no longer among those offered', () => {
    inspect('tell', { label: 'Tell', kind: 'tell', ports: [], standsForId: 'site' }, { standsForOptions: [{ id: 'office', name: 'Reporting office' }] });

    expect(screen.getByLabelText('Tells')).toHaveValue('site');
    expect(screen.getByRole('option', { name: 'North field' })).toBeInTheDocument();
  });

  const linkTo = (thingId: string) => [{ pageId: 'FieldLedger', page: 'Field ledger', address: `/fields/${thingId}` }];

  it('links what a node stands for to the page that edits its kind', () => {
    inspect('tell', { label: 'Tell', kind: 'tell', ports: [], standsForId: 'site' }, { outsideEditorLinksOf: linkTo });

    expect(screen.getByRole('link', { name: 'Open in Field ledger' })).toHaveAttribute('href', '/fields/site');
  });

  it('names each Thing a service step stands for, with a link under the one whose kind has an editing page', () => {
    inspect('decide', decide({ standsForIds: ['site', 's1'] }), {
      outsideEditorLinksOf: (thingId) => (thingId === 'site' ? linkTo(thingId) : []),
    });

    const worksBy = within(screen.getByRole('list', { name: 'Works by' }));
    const [withAPage, withoutAPage] = worksBy.getAllByRole('listitem');
    expect(withAPage).toHaveTextContent('North field');
    expect(within(withAPage).getByRole('link', { name: 'Open in Field ledger' })).toHaveAttribute('href', '/fields/site');
    expect(withoutAPage).toHaveTextContent('Nearest first');
    expect(within(withoutAPage).queryByRole('link')).toBeNull();
  });

  it('says nothing of what a service step stands for where it stands for nothing', () => {
    inspect('decide', decide(), { outsideEditorLinksOf: linkTo });

    expect(screen.queryByText('Works by')).toBeNull();
  });

  it('links each Thing the node chose to the page that edits its kind, and nothing where it chose none', () => {
    inspect('decide', decide({ chosen: { 'decide.strategy': 's2' } }), {
      offeredByPort: { 'decide.strategy': [nearest, cheapest], 'decide.limit': [site] },
      outsideEditorLinksOf: linkTo,
    });

    expect(screen.getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual(['/fields/s2']);
  });

  it('adds, renames and removes what a tell node passes on as an in port and an out port together', () => {
    const onSetPorts = vi.fn();
    const ports = [...passing('a', 'payload'), ...passing('b', 'subject')];

    inspect('tell', { label: 'Tell', kind: 'tell', ports }, { onSetPorts });
    expect(screen.getAllByLabelText(/^Port \d name$/).map((field) => (field as HTMLInputElement).value)).toEqual(['payload', 'subject']);
    fireEvent.change(screen.getByLabelText('Port 1 name'), { target: { value: 'report' } });
    fireEvent.click(screen.getByLabelText('Remove port subject'));
    fireEvent.click(screen.getByText('+ add port'));

    const [renamed, removed, added] = onSetPorts.mock.calls.map(([, each]) => each as PortInformation[]);
    expect(renamed.filter((each) => each.portName === 'report').map((each) => each.portId)).toEqual(['a.in', 'a.out']);
    expect(removed.map((each) => each.portId)).toEqual(['a.in', 'a.out']);
    expect(added.slice(4).map((each) => [each.portName, each.direction])).toEqual([['port3', 'in'], ['port3', 'out']]);
  });

  it('binds a stop node’s in ports to run parameters, and offers it neither ports to add nor choices', () => {
    const ports = [port('things', 'things', 'in'), port('reason', 'reason', 'in'), port('requested', 'requested', 'out')];

    inspect('stop', { label: 'Stop their runs', kind: 'stop', ports });

    expect(screen.getAllByPlaceholderText('from param…')).toHaveLength(2);
    expect(screen.queryByText('+ add port')).not.toBeInTheDocument();
    expect(screen.queryByText('+ add choice')).not.toBeInTheDocument();
  });

  it('offers no rule on the start node', () => {
    inspect('start', { label: 'Start', kind: 'input', ports: [] });

    expect(screen.queryByText('+ add rule')).not.toBeInTheDocument();
  });

  it('adds a choice to a service node under an identifier of its own', () => {
    const onSetChoices = vi.fn();

    inspect('sort', { label: 'Sort', ports: [port('sort.in', 'in', 'in')] }, { onSetChoices });
    fireEvent.click(screen.getByText('+ add choice'));

    const [nodeId, choices] = onSetChoices.mock.calls[0];
    expect(nodeId).toBe('sort');
    expect(choices).toEqual([{ id: expect.any(String), name: 'choice1', when: '', comparesWith: [] }]);
  });

  it('renames a choice, edits its rule and removes it', () => {
    const onSetChoices = vi.fn();
    const large = { id: 'c1', name: 'Large', when: 'outputs.size > 10', comparesWith: [] };

    inspect('sort', { label: 'Sort', ports: [], choices: [large] }, { onSetChoices });
    fireEvent.change(screen.getByLabelText('Name of choice 1'), { target: { value: 'Big' } });
    fireEvent.change(screen.getByLabelText('Rule of choice 1'), { target: { value: 'outputs.size > 20' } });
    fireEvent.click(screen.getByLabelText('Remove choice Large'));

    expect(onSetChoices.mock.calls.map(([, choices]) => choices)).toEqual([
      [{ ...large, name: 'Big' }],
      [{ ...large, when: 'outputs.size > 20' }],
      [],
    ]);
  });

  it('shows what the node chose for an in port that offers Things, and changes or clears it', () => {
    const onSetChosen = vi.fn();

    inspect('decide', decide({ chosen: { 'decide.strategy': 's2' } }), { ...offering, onSetChosen });
    const strategy = screen.getByLabelText('Chosen for strategy');
    expect(strategy).toHaveValue('s2');
    expect(screen.queryByLabelText('Chosen for limit')).not.toBeInTheDocument();
    fireEvent.change(strategy, { target: { value: 's1' } });
    fireEvent.change(strategy, { target: { value: '' } });

    expect(onSetChosen.mock.calls).toEqual([['decide', { 'decide.strategy': 's1' }], ['decide', {}]]);
  });

  it('shows each Thing an in port offers by the words the page gives it, not by its name', () => {
    const worded = new Map([['s1', 'Le plus proche d’abord'], ['s2', 'Le moins cher d’abord']]);
    inspect('decide', decide(), { ...offering, nameOf: (id) => worded.get(id) ?? id });

    expect(within(screen.getByLabelText('Chosen for strategy')).getAllByRole('option').map((option) => option.textContent))
      .toEqual(expect.arrayContaining(['Le plus proche d’abord', 'Le moins cher d’abord']));
  });

  const textsById: Record<string, ChoiceTexts> = {
    s1: { explanation: 'Takes the nearest.', whenToUse: 'Distance matters most.', example: 'One spring close by.' },
    s2: { explanation: 'Takes the cheapest.' },
  };
  const explaining = (changes: Partial<ChoiceExplanations>) =>
    ({ ...offering, explanations: { ...NO_EXPLANATIONS, textsOf: (id: string) => textsById[id] ?? {}, ...changes } });
  const linesOf = (list: HTMLElement) =>
    within(list).getAllByRole('term').map((term) => [term.textContent, term.nextElementSibling?.textContent]);

  it('says what the service of the box does, when to use it and an example', () => {
    inspect('decide', decide(), { explanations: { ...NO_EXPLANATIONS, service: { explanation: 'Picks a spring.', whenToUse: 'Several can serve.', example: 'Two springs, one site.' } } });

    expect(linesOf(screen.getByLabelText('What Decide does'))).toEqual([
      ['What it does', 'Picks a spring.'], ['When to use', 'Several can serve.'], ['Example', 'Two springs, one site.'],
    ]);
  });

  it('says what the chosen Thing does under its port, and every explained choice where the person unfolds them', () => {
    inspect('decide', decide({ chosen: { 'decide.strategy': 's2' } }), explaining({}));

    expect(linesOf(screen.getByLabelText('What Cheapest first does'))).toEqual([['What it does', 'Takes the cheapest.']]);
    const every = screen.getByText('Explain all choices').closest('details')!;
    expect(every).not.toHaveAttribute('open');
    expect([...every.querySelectorAll('dl')].map((list) => list.getAttribute('aria-label'))).toEqual(['Nearest first', 'Cheapest first']);
    expect(every).toHaveTextContent('Distance matters most.');
  });

  it('lists what each choice applies to, and how many in all where it does not name every one', () => {
    inspect('decide', decide(), explaining({
      appliesTo: { s1: { names: ['North catchment', 'East catchment'], count: 12 }, s2: { names: ['South catchment'], count: 1 } },
    }));

    expect(linesOf(screen.getByLabelText('Applies to'))).toEqual([
      ['Nearest first', 'North catchment, East catchment … 12 in all'], ['Cheapest first', 'South catchment'],
    ]);
  });

  it('says only how many a choice applies to while none of their names is here', () => {
    inspect('decide', decide(), explaining({ appliesTo: { s1: { names: [], count: 3 } } }));

    expect(linesOf(screen.getByLabelText('Applies to'))).toEqual([['Nearest first', '3 in all']]);
  });

  it('draws a box as before where neither its service nor what it offers is explained', () => {
    inspect('decide', decide({ chosen: { 'decide.strategy': 's2' } }), offering);

    expect(screen.queryAllByRole('term')).toEqual([]);
    expect(screen.queryByText('Explain all choices')).not.toBeInTheDocument();
    expect(screen.queryByText('Applies to')).not.toBeInTheDocument();
  });

  it('lists only the offered Things for a choice to compare with until every Thing is searched', () => {
    inspect('decide', decide({ choices: [{ id: 'c1', name: 'Accept', when: '', comparesWith: [] }] }), offering);
    fireEvent.focus(screen.getByPlaceholderText('Add a Thing for choice 1 to compare with'));
    expect(listedNames().some((name) => name.startsWith('North field'))).toBe(false);
    expect(listedNames().some((name) => name.startsWith('Nearest first'))).toBe(true);

    fireEvent.click(screen.getByLabelText(SEARCH_THE_OFFERED_KINDS));
    fireEvent.focus(screen.getByPlaceholderText('Add a Thing for choice 1 to compare with'));

    expect(listedNames().some((name) => name.startsWith('North field'))).toBe(true);
  });

  it('adds a Thing found by searching the offered kinds, and turns that search off again', () => {
    const onSetChoices = vi.fn();
    const accept = { id: 'c1', name: 'Accept', when: '', comparesWith: ['s1'] };

    inspect('decide', decide({ choices: [accept] }), { ...offering, onSetChoices });
    const search = screen.getByLabelText(SEARCH_THE_OFFERED_KINDS);
    fireEvent.click(search);
    fireEvent.focus(screen.getByPlaceholderText('Add a Thing for choice 1 to compare with'));
    fireEvent.click(screen.getByText('North field'));

    expect(onSetChoices).toHaveBeenCalledWith('decide', [{ ...accept, comparesWith: ['s1', 'site'] }]);
    expect(search).not.toBeChecked();
  });

  // The page fetches the wider list only while a choice is searching it, so it has to be told when one
  // starts and when the last one stops — a search turned off by an addition, or by the inspector closing.
  it('tells the page while any choice searches the offered kinds, and says how many Things they hold', () => {
    const onWiden = vi.fn();
    const choices = [
      { id: 'c1', name: 'Accept', when: '', comparesWith: [] },
      { id: 'c2', name: 'Refuse', when: '', comparesWith: [] },
    ];

    const { unmount } = render(<NodeInspector nodeId="decide" data={decide({ choices })} wiredInputs={new Set()}
      offeredByPort={offering.offeredByPort} widerList={[nearest, cheapest, site]} onWiden={onWiden} nameOf={(id) => names.get(id) ?? id}
      standsForOptions={[]} onSetStandsFor={vi.fn()} onSetPorts={vi.fn()} onSetBinding={vi.fn()} onSetChosen={vi.fn()} onSetChoices={vi.fn()} onSetRule={vi.fn()}
      waitChoices={NO_WAIT_CHOICES} onSetWait={vi.fn()} relateChoices={NO_RELATE_CHOICES} onSetRetry={vi.fn()} onSetItemSettings={vi.fn()} onRemoveFixedValue={vi.fn()} outsideEditorLinksOf={() => []}
      explanations={NO_EXPLANATIONS} onClose={vi.fn()} />);
    expect(onWiden).toHaveBeenLastCalledWith(false);
    expect(screen.queryByRole('status')).not.toBeInTheDocument();

    const [first, second] = screen.getAllByLabelText(SEARCH_THE_OFFERED_KINDS);
    fireEvent.click(first);
    expect(onWiden).toHaveBeenLastCalledWith(true);
    expect(screen.getByRole('status')).toHaveTextContent('3 Things of those kinds');

    fireEvent.click(second);
    fireEvent.click(first);
    expect(onWiden).toHaveBeenLastCalledWith(true);

    fireEvent.click(second);
    expect(onWiden).toHaveBeenLastCalledWith(false);

    fireEvent.click(first);
    expect(onWiden).toHaveBeenLastCalledWith(true);
    unmount();
    expect(onWiden).toHaveBeenLastCalledWith(false);
  });

  it('shows the Things a choice compares with and stops comparing with one', () => {
    const onSetChoices = vi.fn();
    const accept = { id: 'c1', name: 'Accept', when: '', comparesWith: ['s1', 'site'] };

    inspect('decide', decide({ choices: [accept] }), { ...offering, onSetChoices });
    fireEvent.click(screen.getByLabelText('Stop comparing with North field'));

    expect(onSetChoices).toHaveBeenCalledWith('decide', [{ ...accept, comparesWith: ['s1'] }]);
  });
});

describe('a wait box in the inspector', () => {
  const states = [
    { id: 'discovered', name: 'Discovered', judgedKindId: 'site-kind', judgedKindName: 'Site' },
    { id: 'decided', name: 'Decided', judgedKindId: 'submission-kind', judgedKindName: 'Submission' },
  ];
  const decidedBy = thing('decided-by', 'decidedBy');
  const locatedIn = thing('located-in', 'locatedIn');
  const predicatesFrom = (kindId: string | undefined) => (kindId === 'submission-kind' ? [decidedBy] : [decidedBy, locatedIn]);
  const waitBox = (waitsFor?: string, follows?: string): PipelineNodeData =>
    ({ label: 'Wait', kind: 'wait', ports: [], waitsFor, follows });

  it('offers every state grouped by the kind it judges, and sets the one chosen', () => {
    const onSetWait = vi.fn();
    inspect('wait', waitBox(), { waitChoices: { states, predicatesFrom }, onSetWait });

    expect(screen.getByRole('group', { name: 'Site' })).toBeInTheDocument();
    expect(screen.getByRole('group', { name: 'Submission' })).toBeInTheDocument();
    fireEvent.change(screen.getByRole('combobox', { name: 'Waits for' }), { target: { value: 'decided' } });
    expect(onSetWait).toHaveBeenCalledWith('wait', { waitsFor: 'decided', follows: undefined });
  });

  it('offers the predicates of the chosen state\'s kind to follow, and keeps one followed that the kind no longer offers', () => {
    const onSetWait = vi.fn();
    const nameOf = (id: string) => [decidedBy, locatedIn].find((predicate) => predicate.Id === id)?.Name ?? id;
    inspect('wait', waitBox('decided', 'located-in'), { waitChoices: { states, predicatesFrom }, onSetWait, nameOf });

    const follows = screen.getByRole('combobox', { name: 'Then follows' });
    expect(within(follows).getAllByRole('option').map((option) => option.textContent)).toEqual(['nothing chosen', 'locatedIn', 'decidedBy']);
    fireEvent.change(follows, { target: { value: 'decided-by' } });
    expect(onSetWait).toHaveBeenCalledWith('wait', { waitsFor: 'decided', follows: 'decided-by' });
  });

  it('sets the most minutes the box waits, and an empty field waits with no limit', () => {
    const onSetWait = vi.fn();
    inspect('wait', { ...waitBox('decided'), waitsAtMostMinutes: 90 }, { waitChoices: { states, predicatesFrom }, onSetWait });

    const limit = screen.getByRole('spinbutton', { name: 'Waits at most (minutes)' });
    expect(limit).toHaveValue(90);
    fireEvent.change(limit, { target: { value: '120' } });
    expect(onSetWait).toHaveBeenLastCalledWith('wait', { waitsAtMostMinutes: 120 });
    fireEvent.change(limit, { target: { value: '' } });
    expect(onSetWait).toHaveBeenLastCalledWith('wait', { waitsAtMostMinutes: undefined });
  });

  it('changes a limit in real minutes to another number of real minutes, and an empty field waits with no limit', () => {
    const onSetWait = vi.fn();
    inspect('wait', { ...waitBox('decided'), waitsAtMostRealMinutes: 10 }, { waitChoices: { states, predicatesFrom }, onSetWait });

    expect(screen.getByRole('combobox', { name: 'Counted in' })).toHaveValue('real');
    const limit = screen.getByRole('spinbutton', { name: 'Waits at most (real minutes)' });
    expect(limit).toHaveValue(10);
    fireEvent.change(limit, { target: { value: '15' } });
    expect(onSetWait).toHaveBeenLastCalledWith('wait', { waitsAtMostRealMinutes: 15 });
    fireEvent.change(limit, { target: { value: '' } });
    expect(onSetWait).toHaveBeenLastCalledWith('wait', { waitsAtMostRealMinutes: undefined });
  });

  it('moves a limit to the other clock, so the box holds one clock only', () => {
    const onSetWait = vi.fn();
    inspect('wait', { ...waitBox('decided'), waitsAtMostRealMinutes: 10 }, { waitChoices: { states, predicatesFrom }, onSetWait });

    const clock = screen.getByRole('combobox', { name: 'Counted in' });
    expect(within(clock).getAllByRole('option').map((option) => option.textContent)).toEqual(['model minutes', 'real minutes']);
    fireEvent.change(clock, { target: { value: 'model' } });
    expect(onSetWait).toHaveBeenLastCalledWith('wait', { waitsAtMostMinutes: 10, waitsAtMostRealMinutes: undefined });
  });

  it('moves a limit in model minutes to real minutes', () => {
    const onSetWait = vi.fn();
    inspect('wait', { ...waitBox('decided'), waitsAtMostMinutes: 90 }, { waitChoices: { states, predicatesFrom }, onSetWait });

    expect(screen.getByRole('combobox', { name: 'Counted in' })).toHaveValue('model');
    fireEvent.change(screen.getByRole('combobox', { name: 'Counted in' }), { target: { value: 'real' } });
    expect(onSetWait).toHaveBeenLastCalledWith('wait', { waitsAtMostMinutes: undefined, waitsAtMostRealMinutes: 90 });
  });

  it('sets a first limit in real minutes on a box with none', () => {
    const onSetWait = vi.fn();
    inspect('wait', waitBox('decided'), { waitChoices: { states, predicatesFrom }, onSetWait });

    fireEvent.change(screen.getByRole('combobox', { name: 'Counted in' }), { target: { value: 'real' } });
    expect(onSetWait).not.toHaveBeenCalled();
    fireEvent.change(screen.getByRole('spinbutton', { name: 'Waits at most (real minutes)' }), { target: { value: '20' } });
    expect(onSetWait).toHaveBeenLastCalledWith('wait', { waitsAtMostRealMinutes: 20 });
  });
});

describe('a relate box in the inspector', () => {
  const relate = (changes: Partial<PipelineNodeData> = {}): PipelineNodeData =>
    ({ label: 'Work it out', kind: 'relate', ports: [port('relate.thing.in', 'thing', 'in')], ...changes });
  const choices = {
    predicates: [{ id: 'worksOut', name: 'rechnet aus' }],
    readingOf: (id: string) => (id === 'worksOut'
      ? { name: 'rechnet aus', state: 'Ausgerechnet', service: 'Rechendienst' }
      : { name: 'worksOut connection', refusal: "'worksOut connection' is a connection: a relate box stands for the predicate that names a connection along 'notifies'" }),
  };

  it('offers the predicates the orchestrator accepts by their name in the page language, and sets the one chosen', () => {
    const onSetStandsFor = vi.fn();
    inspect('relate', relate(), { relateChoices: choices, onSetStandsFor });

    const select = screen.getByLabelText('Relates along');
    expect(within(select).getAllByRole('option').map((option) => option.textContent)).toEqual(['nothing chosen', 'rechnet aus']);
    fireEvent.change(select, { target: { value: 'worksOut' } });
    expect(onSetStandsFor).toHaveBeenCalledWith('relate', 'worksOut');
  });

  it('shows the state the box will wait for and the service it calls, read through the connection', () => {
    inspect('relate', relate({ standsForId: 'worksOut' }), { relateChoices: choices });
    expect(screen.getByText('Ausgerechnet')).toBeInTheDocument();
    expect(screen.getByText('Rechendienst')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('keeps a box loaded standing for something the orchestrator would refuse, and shows why', () => {
    const onSetStandsFor = vi.fn();
    inspect('relate', relate({ standsForId: 'worksOutConnection' }), { relateChoices: choices, onSetStandsFor });

    expect((screen.getByLabelText('Relates along') as HTMLSelectElement).value).toBe('worksOutConnection');
    expect(screen.getByRole('alert')).toHaveTextContent("'worksOut connection' is a connection");
    expect(onSetStandsFor).not.toHaveBeenCalled();
  });

  it('says when no predicate in the model can be related along', () => {
    inspect('relate', relate(), { relateChoices: { predicates: [], readingOf: (id: string) => ({ name: id }) } });
    expect(screen.getByText('No predicate here names a connection that binds a service and is proven by one state.')).toBeInTheDocument();
  });

  it('sets the most minutes the box waits, empty for no limit', () => {
    const onSetWait = vi.fn();
    inspect('relate', relate({ standsForId: 'worksOut', waitsAtMostMinutes: 30 }), { relateChoices: choices, onSetWait });
    const limit = screen.getByLabelText('Waits at most (minutes)');
    fireEvent.change(limit, { target: { value: '45' } });
    expect(onSetWait).toHaveBeenLastCalledWith('relate', { waitsAtMostMinutes: 45 });
    fireEvent.change(limit, { target: { value: '' } });
    expect(onSetWait).toHaveBeenLastCalledWith('relate', { waitsAtMostMinutes: undefined });
  });
});

describe('the retry settings of a node that calls a service', () => {
  const RETRY_LABELS = ['Attempts', 'Pause before the second attempt (minutes)', 'Pause grows by', 'Random share added to the pause', 'Keeps trying for (minutes)'];

  it('offers the count and greys out the other four while the count is empty, because the orchestrator reads none of them then', () => {
    inspect('decide', decide());

    expect(screen.getByLabelText('Attempts')).toBeEnabled();
    for (const label of RETRY_LABELS.slice(1)) expect(screen.getByLabelText(label)).toBeDisabled();
  });

  it('sets each number, keeping the others, and empties one whose field is cleared', () => {
    const onSetRetry = vi.fn();
    inspect('decide', decide({ retry: { attempts: 3, pauseMinutes: 2 } }), { onSetRetry });

    fireEvent.change(screen.getByLabelText('Pause grows by'), { target: { value: '1.5' } });
    expect(onSetRetry).toHaveBeenLastCalledWith('decide', { attempts: 3, pauseMinutes: 2, pauseGrowth: 1.5 });
    fireEvent.change(screen.getByLabelText('Pause before the second attempt (minutes)'), { target: { value: '' } });
    expect(onSetRetry).toHaveBeenLastCalledWith('decide', { attempts: 3, pauseMinutes: undefined });
  });

  it('says which failures are tried again', () => {
    inspect('decide', decide());

    expect(screen.getByText(/never reached its service is tried again/)).toBeInTheDocument();
  });

  it('offers no retry settings on a node the orchestrator runs itself', () => {
    inspect('wait', { label: 'Wait', kind: 'wait', ports: [] });

    expect(screen.queryByLabelText('Attempts')).toBeNull();
  });

  it('lists each attempt of the chosen run, with how it ended and its error', () => {
    const attempts = [
      { number: 1, startedUtc: '2030-06-01T12:00:00Z', finishedUtc: '2030-06-01T12:00:03Z', status: 'failed', error: 'connection refused' },
      { number: 2, startedUtc: '2030-06-01T12:01:00Z', finishedUtc: '2030-06-01T12:01:05Z', status: 'succeeded' },
    ];
    inspect('decide', decide({ retry: { attempts: 3 } }), { attempts });

    const rows = within(screen.getByRole('list', { name: 'Attempts in this run' })).getAllByRole('listitem');
    expect(rows).toHaveLength(2);
    expect(rows[0]).toHaveTextContent('1');
    expect(rows[0]).toHaveTextContent('failed');
    expect(rows[0]).toHaveTextContent('connection refused');
    expect(rows[1]).toHaveTextContent('succeeded');
  });
});

describe('how a node that calls a service runs over a list', () => {
  it('shows what happens after a failed item and how many items run at once, and changes each', () => {
    const onSetItemSettings = vi.fn();
    inspect('decide', decide({ onItemError: 'continue', itemsAtOnce: 1 }), { onSetItemSettings });

    expect(screen.getByLabelText('After a failed item')).toHaveValue('continue');
    expect(screen.getByLabelText('Items at once')).toHaveValue(1);
    fireEvent.change(screen.getByLabelText('After a failed item'), { target: { value: 'fail' } });
    expect(onSetItemSettings).toHaveBeenLastCalledWith('decide', { onItemError: 'fail' });
    fireEvent.change(screen.getByLabelText('Items at once'), { target: { value: '4' } });
    expect(onSetItemSettings).toHaveBeenLastCalledWith('decide', { itemsAtOnce: 4 });
    fireEvent.change(screen.getByLabelText('Items at once'), { target: { value: '' } });
    expect(onSetItemSettings).toHaveBeenLastCalledWith('decide', { itemsAtOnce: null });
  });

  it('shows a node that states neither as the orchestrator runs it: it stops, with no number of its own', () => {
    inspect('decide', decide());

    expect(screen.getByLabelText('After a failed item')).toHaveValue('fail');
    expect(screen.getByLabelText('Items at once')).toHaveValue(null);
  });

  it('offers neither on a node the orchestrator runs itself', () => {
    inspect('wait', { label: 'Wait', kind: 'wait', ports: [] });

    expect(screen.queryByLabelText('After a failed item')).toBeNull();
    expect(screen.queryByLabelText('Items at once')).toBeNull();
  });
});

describe('the fixed values a node sends with every call', () => {
  const fixedValues = {
    region: { typeInfo: 'vos.String' as const, value: 'north' },
    catchments: { typeInfo: 'vos.LongInteger' as const, value: 12 },
    season: { typeInfo: 'vos.String' as const, value: null },
    wording: { typeInfo: 'vos.String' as const, value: '{"en":"Read each spring"}' },
  };

  it('lists each by name and value, leaving out one already removed and the words the node is shown by', () => {
    inspect('decide', decide({ fixedValues }));

    const rows = within(screen.getByRole('list', { name: 'Sent with every call' })).getAllByRole('listitem');
    expect(rows.map((row) => row.textContent)).toEqual([expect.stringContaining('region'), expect.stringContaining('catchments')]);
    expect(rows[0]).toHaveTextContent('north');
    expect(rows[1]).toHaveTextContent('12');
  });

  it('removes one by name', () => {
    const onRemoveFixedValue = vi.fn();
    inspect('decide', decide({ fixedValues }), { onRemoveFixedValue });

    fireEvent.click(screen.getByLabelText('Remove region'));

    expect(onRemoveFixedValue).toHaveBeenCalledWith('decide', 'region');
  });

  it('says nothing of them where the node sends none', () => {
    inspect('decide', decide({ fixedValues: { wording: fixedValues.wording } }));

    expect(screen.queryByRole('list', { name: 'Sent with every call' })).toBeNull();
  });
});

describe('the rules of a node for each kind of failure', () => {
  it('lists each kind with its attempts and its pause in seconds, and offers no field to change them', () => {
    const failureRules = [{
      id: 'rule', name: 'Site not reached', kindOfFailureIds: ['site'], archetypeIds: [],
      values: {
        attempts: { typeInfo: 'vos.LongInteger' as const, value: 5 }, pauseSeconds: { typeInfo: 'vos.Double' as const, value: 2.5 },
      },
    }];
    inspect('decide', decide({ failureRules }));

    const list = screen.getByRole('list', { name: 'Tries again by kind of failure' });
    expect(list).toHaveTextContent('North field');
    expect(list).toHaveTextContent('5');
    expect(list).toHaveTextContent('2.5');
    expect(within(list).queryAllByRole('spinbutton')).toEqual([]);
    expect(within(list).queryAllByRole('button')).toEqual([]);
  });
});
