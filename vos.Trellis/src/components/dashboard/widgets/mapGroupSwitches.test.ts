import { beforeEach, describe, expect, it } from 'vitest';
import { storedMapGroupSwitches, storeMapGroupSwitch } from './mapGroupSwitches';

const browserStorage = () => localStorage;
const refused = (): Storage => {
  throw new DOMException('The storage is blocked', 'SecurityError');
};

describe('the switches of a map\'s groups', () => {
  beforeEach(() => localStorage.clear());

  it('holds only the switches a person used, each as it was left', () => {
    expect(storedMapGroupSwitches(browserStorage)).toEqual({});

    storeMapGroupSwitch(browserStorage, 'water', true);
    storeMapGroupSwitch(browserStorage, 'land', false);
    storeMapGroupSwitch(browserStorage, 'water', false);

    expect(storedMapGroupSwitches(browserStorage)).toEqual({ water: false, land: false });
  });

  it.each(['not json', 'null', '["water"]', '{"water":"on"}'])('reads no switch from %s', (held) => {
    storeMapGroupSwitch(browserStorage, 'water', true);
    localStorage.setItem(localStorage.key(0)!, held);

    expect(storedMapGroupSwitches(browserStorage)).toEqual({});
  });

  it('reads nothing and does not fail where the browser refuses its storage', () => {
    expect(() => storeMapGroupSwitch(refused, 'water', true)).not.toThrow();
    expect(storedMapGroupSwitches(refused)).toEqual({});
  });
});
