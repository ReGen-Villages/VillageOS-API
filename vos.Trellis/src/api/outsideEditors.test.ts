import { describe, it, expect } from 'vitest';
import { modelIndexFor, type VosRelationship, type VosThing } from '@tendril-ui/tendril';
import { OUTSIDE_EDITOR_ROLE, addressIsAccepted, outsideEditorLinks, outsideEditorsIn } from './outsideEditors';
import { modelWithOutsideEditors, thing, relates, SPRING_LEDGER_WORDING } from './outsideEditors.test.fixture';

function linksOf(thingId: string, things: VosThing[], relationships: VosRelationship[], language = 'en') {
  return outsideEditorLinks(thingId, outsideEditorsIn(modelIndexFor(things, relationships)), language);
}

describe('the link from a Thing to the page that edits its kind', () => {
  it('is drawn for a Thing of a kind that relates to a page, with the identifier in the address', () => {
    const [things, relationships] = modelWithOutsideEditors();

    expect(linksOf('spring one', things, relationships)).toEqual([
      { pageId: 'SpringLedger', page: 'Spring ledger', address: '/springs/spring%20one' },
    ]);
  });

  it('names the page in the page language, and by the name the model gives it where it words none', () => {
    const [things, relationships] = modelWithOutsideEditors();
    const unworded = things.map((held) => (held.Id === 'SpringLedger' ? { ...held, Properties: { address: '/springs/{id}' } } : held));

    expect(linksOf('spring one', things, relationships, 'nl')[0].page).toBe(SPRING_LEDGER_WORDING.nl);
    expect(linksOf('spring one', unworded, relationships)[0].page).toBe('SpringLedger');
  });

  it('is drawn for a Thing whose kind reaches such a kind through is', () => {
    const [things, relationships] = modelWithOutsideEditors(
      [thing('ThermalSpring'), thing('spring two')],
      [relates('ThermalSpring', 'is', 'Spring'), relates('spring two', 'is', 'ThermalSpring')],
    );

    expect(linksOf('spring two', things, relationships).map((link) => link.pageId)).toEqual(['SpringLedger']);
  });

  it('is the nearer kind\'s where a nearer kind relates to a page of its own', () => {
    const [things, relationships] = modelWithOutsideEditors(
      [thing('ThermalSpring'), thing('spring two'), thing('ThermalLedger', { address: '/thermal?spring={id}' })],
      [
        relates('ThermalSpring', 'is', 'Spring'), relates('spring two', 'is', 'ThermalSpring'),
        relates('ThermalLedger', 'is', 'OutsidePage'), relates('ThermalSpring', 'tendedIn', 'ThermalLedger'),
      ],
    );

    expect(linksOf('spring two', things, relationships)).toEqual([
      { pageId: 'ThermalLedger', page: 'ThermalLedger', address: '/thermal?spring=spring%20two' },
    ]);
  });

  it('is drawn once for each page where a Thing is of two kinds that each relate to one', () => {
    const [things, relationships] = modelWithOutsideEditors(
      [thing('Reservoir'), thing('ReservoirLedger', { address: '/reservoirs/{id}' })],
      [
        relates('spring one', 'is', 'Reservoir'), relates('ReservoirLedger', 'is', 'OutsidePage'),
        relates('Reservoir', 'tendedIn', 'ReservoirLedger'),
      ],
    );

    expect(linksOf('spring one', things, relationships).map((link) => link.pageId).sort()).toEqual(['ReservoirLedger', 'SpringLedger']);
  });

  it('is not drawn for a Thing none of whose kinds relates to a page', () => {
    const [things, relationships] = modelWithOutsideEditors([thing('Array'), thing('array one')], [relates('array one', 'is', 'Array')]);

    expect(linksOf('array one', things, relationships)).toEqual([]);
  });

  it('is not drawn for the kind itself, which is no Thing of that kind', () => {
    const [things, relationships] = modelWithOutsideEditors();

    expect(linksOf('Spring', things, relationships)).toEqual([]);
  });

  it('is not drawn toward a Thing that is not of the kind the role binds', () => {
    const [things, relationships] = modelWithOutsideEditors(
      [thing('a note', { address: '/notes/{id}' })],
      [relates('Spring', 'tendedIn', 'a note')],
    );

    expect(linksOf('spring one', things, relationships).map((link) => link.pageId)).toEqual(['SpringLedger']);
  });

  it('is drawn toward a page whose own kind reaches the kind the role binds through is', () => {
    const [things, relationships] = modelWithOutsideEditors(
      [thing('Reservoir'), thing('reservoir one'), thing('LedgerPage'), thing('ReservoirLedger', { address: '/reservoirs/{id}' })],
      [
        relates('reservoir one', 'is', 'Reservoir'), relates('Reservoir', 'tendedIn', 'ReservoirLedger'),
        relates('ReservoirLedger', 'is', 'LedgerPage'), relates('LedgerPage', 'is', 'OutsidePage'),
      ],
    );

    expect(linksOf('reservoir one', things, relationships).map((link) => link.pageId)).toEqual(['ReservoirLedger']);
  });

  it('is not drawn toward a Thing whose kinds are each other\'s kind and never reach the kind the role binds', () => {
    const [things, relationships] = modelWithOutsideEditors(
      [thing('Reservoir'), thing('reservoir one'), thing('Note'), thing('Memo'), thing('a note', { address: '/notes/{id}' })],
      [
        relates('reservoir one', 'is', 'Reservoir'), relates('Reservoir', 'tendedIn', 'a note'),
        relates('a note', 'is', 'Note'), relates('Note', 'is', 'Memo'), relates('Memo', 'is', 'Note'),
      ],
    );

    expect(linksOf('reservoir one', things, relationships)).toEqual([]);
  });

  it('is not drawn in a model that binds neither role', () => {
    const [things, relationships] = modelWithOutsideEditors();
    const unbound = relationships.filter((relationship) => !Object.values(OUTSIDE_EDITOR_ROLE).includes(relationship.SubjectId as never));

    expect(linksOf('spring one', things, unbound)).toEqual([]);
  });

  it('ends on a model whose kinds are each other\'s kind', () => {
    const [things, relationships] = modelWithOutsideEditors(
      [thing('Array'), thing('Catchment'), thing('array one')],
      [relates('array one', 'is', 'Array'), relates('Array', 'is', 'Catchment'), relates('Catchment', 'is', 'Array')],
    );

    expect(linksOf('array one', things, relationships)).toEqual([]);
  });

  it.each([
    'https://springs.example/{id}',
    'springs/{id}',
    '//springs.example/{id}',
    '/\\springs.example/{id}',
    '/springs\\{id}',
    '/springs /{id}',
    '/\t/springs.example/{id}',
    '/springs\u0000/{id}',
    '/api/things/{id}',
    '/API/things/{id}',
    '/api?thing={id}',
    '/api#{id}',
    '/springs',
    '',
    undefined,
    7,
  ])('is not drawn for the address %j', (address) => {
    const [things, relationships] = modelWithOutsideEditors();
    const readdressed = things.map((held) => (held.Id === 'SpringLedger' ? { ...held, Properties: { address } } : held));

    expect(addressIsAccepted(address)).toBe(false);
    expect(linksOf('spring one', readdressed, relationships)).toEqual([]);
  });

  it.each(['/springs/{id}', '/ledger/springs/{id}/flow', '/ledger?spring={id}', '/apiary/{id}'])('accepts the address %j', (address) => {
    expect(addressIsAccepted(address)).toBe(true);
  });

  it('puts the identifier in every place the address holds for it', () => {
    const [things, relationships] = modelWithOutsideEditors();
    const twice = things.map((held) => (held.Id === 'SpringLedger' ? { ...held, Properties: { address: '/springs/{id}?opened={id}' } } : held));

    expect(linksOf('spring one', twice, relationships)[0].address).toBe('/springs/spring%20one?opened=spring%20one');
  });
});
