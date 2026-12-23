import { describe, expect, it } from 'vitest';
import { movedShare, type SharePart } from './shareMoves';

const food: SharePart = { id: 'food', share: 60, most: 70, step: 1, laidOver: false };
const water: SharePart = { id: 'water', share: 10, most: 20, step: 1, laidOver: false };
const solar: SharePart = { id: 'solar', share: 25, most: 100, step: 1, laidOver: true };
const parts = [food, water, solar];

describe('moving one part of a whole', () => {
  it('goes up and down by the step the model gives', () => {
    expect(movedShare(food, 61, parts, new Map())).toEqual({ share: 61 });
    expect(movedShare(food, 59, parts, new Map())).toEqual({ share: 59 });
  });

  it('stops at the most the model leaves for it, and says what that is', () => {
    expect(movedShare(food, 71, parts, new Map())).toEqual({ share: 70, stoppedAt: 70 });
  });

  it('counts what another part took or gave back and the model does not hold yet', () => {
    expect(movedShare(food, 70, parts, new Map([['water', 14]]))).toEqual({ share: 66, stoppedAt: 66 });
    expect(movedShare(food, 72, parts, new Map([['water', 7]]))).toEqual({ share: 72 });
  });

  it('takes no room from the others for a part laid over them, and none from it for theirs', () => {
    expect(movedShare(food, 70, parts, new Map([['solar', 90]]))).toEqual({ share: 70 });
    expect(movedShare(solar, 90, parts, new Map([['food', 70]]))).toEqual({ share: 90 });
  });

  it('never goes below nothing', () => {
    expect(movedShare({ ...water, share: 0.4 }, -0.6, parts, new Map())).toEqual({ share: 0 });
  });

  it('keeps a share without the noise of adding decimals', () => {
    expect(movedShare({ ...food, share: 62.57 }, 62.57 + 0.1, parts, new Map())).toEqual({ share: 62.67 });
  });

  it('is not limited where the model does not know the most', () => {
    expect(movedShare({ ...food, most: null }, 95, parts, new Map([['water', 14]]))).toEqual({ share: 95 });
  });
});
