/// <reference types="node" />
import { describe, it, expect } from 'vitest';
import { readFileSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { NAVIGATION_AND_SETTINGS } from '../api/dashboardSubscription';
import { OUTSIDE_EDITOR_ROLE } from '../api/outsideEditors';
import { ROLE } from './model';
import { FOLLOWED_ONE_STEP, KINDS_READ, PIPELINE_PAGE } from './subscription';

const PIPELINE_DIRECTORY = dirname(fileURLToPath(import.meta.url));

/** A role the page walks, through `thingsOf` or `isOf`, and does not ask for leaves the page showing nothing of
 *  that kind with no word, so the list is read off the sources rather than kept by hand. */
function rolesReadAsKinds(): Set<string> {
  const roles = new Set<string>();
  for (const file of ['model.ts', 'catalysts.ts', 'serialize.ts', 'stop.ts', 'handOver.ts', 'connectionSettings.ts']) {
    const source = readFileSync(join(PIPELINE_DIRECTORY, file), 'utf8');
    for (const [, role] of source.matchAll(/\b(?:thingsOf|isOf)\((?:[^,()]+,\s*)?ROLE\.(\w+)\)/g)) roles.add(role);
  }
  return roles;
}

describe('the Pipelines page subscription', () => {
  it('keeps asking for what the navigation and the display settings are read from', () => {
    expect(PIPELINE_PAGE.ids).toEqual(expect.arrayContaining(NAVIGATION_AND_SETTINGS.ids!));
    expect(PIPELINE_PAGE.boundTypes).toEqual(expect.arrayContaining(NAVIGATION_AND_SETTINGS.boundTypes!));
    expect(PIPELINE_PAGE.boundArchetypes).toEqual(expect.arrayContaining(NAVIGATION_AND_SETTINGS.boundArchetypes!));
    expect(PIPELINE_PAGE.names).toEqual(expect.arrayContaining(NAVIGATION_AND_SETTINGS.names!));
  });

  it('asks for every role Thing by identifier, and for what each binds', () => {
    for (const role of Object.values(ROLE)) {
      expect(PIPELINE_PAGE.ids).toContain(role);
      expect([...PIPELINE_PAGE.boundTypes!, ...PIPELINE_PAGE.boundArchetypes!]).toContain(role);
    }
  });

  it('asks for the members of every kind the page reads, and for no other role\'s members', () => {
    const read = rolesReadAsKinds();
    expect(read.size).toBeGreaterThan(0);
    for (const role of read) expect(KINDS_READ).toContain(ROLE[role as keyof typeof ROLE]);
    for (const role of PIPELINE_PAGE.boundArchetypes!) expect(KINDS_READ).not.toContain(role);
  });

  it('asks for the node runs, which the orchestrator writes and no read names by role', () => {
    expect(KINDS_READ).toContain(ROLE.NodeRun);
  });

  it('follows each connection one step back along notifies, to the predicate a relationship along which calls it', () => {
    expect(PIPELINE_PAGE.traverse).toContainEqual({ predicateRole: ROLE.NotifiedConnection, direction: 'incoming' });
  });

  it('follows one step along the predicates that reach Things no role does, by role, and keeps following', () => {
    expect(PIPELINE_PAGE.traverse).toEqual(expect.arrayContaining(FOLLOWED_ONE_STEP.map((role) => ({ predicateRole: role }))));
    expect(FOLLOWED_ONE_STEP).toEqual(expect.arrayContaining([ROLE.StandsFor, ROLE.Choice, ROLE.ComparesWith]));
    expect(PIPELINE_PAGE.includeLaterMatches).toBe(true);
  });

  it('follows each node to its rules for a kind of failure and each rule to its kind, which a draft copies', () => {
    expect(ROLE.HoldsFailureRule).toBe('322b93eb-6dac-5e3c-802e-feecb38a3bca');
    expect(ROLE.OfFailureKind).toBe('ba359165-cdba-5925-927f-b9d53fd3f8be');
    expect(FOLLOWED_ONE_STEP).toEqual(expect.arrayContaining([ROLE.HoldsFailureRule, ROLE.OfFailureKind]));
  });

  it('follows each run to the Thing it is about and each node run to the Things it produced, which a trace is opened on', () => {
    expect(FOLLOWED_ONE_STEP).toEqual(expect.arrayContaining([ROLE.RunSubject, ROLE.ProducedThing]));
  });

  it('asks for the pages that edit a kind outside the console and the predicate a kind relates to one along', () => {
    expect(PIPELINE_PAGE.ids).toEqual(expect.arrayContaining([OUTSIDE_EDITOR_ROLE.Page, OUTSIDE_EDITOR_ROLE.EditedIn]));
    expect(PIPELINE_PAGE.boundTypes).toContain(OUTSIDE_EDITOR_ROLE.Page);
    expect(PIPELINE_PAGE.boundArchetypes).toContain(OUTSIDE_EDITOR_ROLE.EditedIn);
  });

  it('asks for the built-in predicates the page matches by name, and for no predicate named has or of', () => {
    expect(PIPELINE_PAGE.names).toEqual(expect.arrayContaining(['is', 'binds']));
    expect(PIPELINE_PAGE.names).not.toContain('has');
    expect(PIPELINE_PAGE.names).not.toContain('of');
  });

  it('asks for each role that binds a pipeline\'s joins and a run\'s records by identifier, and for the predicate it binds', () => {
    const joins = [
      ROLE.HoldsBox, ROLE.HoldsPort, ROLE.CallsThrough, ROLE.RunsOn, ROLE.HoldsWire, ROLE.HoldsPath,
      ROLE.HoldsRun, ROLE.HoldsNodeRun, ROLE.HoldsAttempt, ROLE.HoldsMessage, ROLE.RunOf, ROLE.NodeRunOf,
    ];
    expect(new Set(joins).size).toBe(joins.length);
    expect(PIPELINE_PAGE.ids).toEqual(expect.arrayContaining(joins));
    expect(PIPELINE_PAGE.boundArchetypes).toEqual(expect.arrayContaining(joins));
  });

  it('asks for neither the whole model nor any kind by name', () => {
    expect(PIPELINE_PAGE.all).toBeUndefined();
    expect(PIPELINE_PAGE.types).toBeUndefined();
  });
});
