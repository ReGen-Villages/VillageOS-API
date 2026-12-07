import { describe, it, expect } from 'vitest';
import { figuresSentence } from './figuresSentence';

describe('figuresSentence', () => {
  it('puts each figure in the place its name marks', () => {
    expect(figuresSentence('{days} days a year at or above {level} m', { days: '42', level: '3.5' }))
      .toBe('42 days a year at or above 3.5 m');
  });

  it('gives no sentence where a named place has no figure', () => {
    expect(figuresSentence('{days} days a year at or above {level} m', { days: '42', level: null })).toBeNull();
    expect(figuresSentence('{days} days a year', {})).toBeNull();
  });

  it('gives wording that marks no place as written', () => {
    expect(figuresSentence('Measured at the spring', { days: '42' })).toBe('Measured at the spring');
  });
});
