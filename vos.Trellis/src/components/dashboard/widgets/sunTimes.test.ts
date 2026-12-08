import { describe, expect, it } from 'vitest';
import { sunTimes } from './sunTimes';

describe('when the sun rises and sets', () => {
  // At 26° south, in local time: a summer day at the start of January, a winter day near the solstice.
  it('gives a long day in the southern summer and a short one in its winter', () => {
    const summer = sunTimes(1, -26, 28, 2);
    const winter = sunTimes(172, -26, 28, 2);
    expect(summer.sunrise).toBeGreaterThan(5);
    expect(summer.sunrise).toBeLessThan(5.5);
    expect(summer.sunset).toBeGreaterThan(19);
    expect(summer.sunset).toBeLessThan(19.5);
    expect(winter.sunrise).toBeGreaterThan(6.7);
    expect(winter.sunset).toBeLessThan(17.6);
  });

  it('answers a day with no night beyond the polar circle in summer, and no day in winter', () => {
    const midsummer = sunTimes(172, 78, 15, 1);
    expect(midsummer.sunset - midsummer.sunrise).toBeCloseTo(24, 5);
    const midwinter = sunTimes(355, 78, 15, 1);
    expect(midwinter.sunset - midwinter.sunrise).toBeCloseTo(0, 5);
  });

  it("puts the sun at the Earth's tilt on the June solstice", () => {
    const earthsTilt = 23.44;
    const horizonAltitude = -0.833;
    const degrees = Math.PI / 180;
    const { sunrise, sunset } = sunTimes(172, 0, 0, 0);
    const halfDayAngle = ((sunset - sunrise) / 2) * 15 * degrees;
    // At the equator the half day depends on the sun's angle alone, so the angle can be worked back from it.
    const sunsAngle = Math.acos(Math.sin(horizonAltitude * degrees) / Math.cos(halfDayAngle)) / degrees;
    expect(Math.abs(sunsAngle - earthsTilt)).toBeLessThanOrEqual(0.05);
  });

  // 16 hours 12.2 minutes is the day length the sun's position gives there, from its mean longitude and mean anomaly.
  it('gives the June solstice at 49° north its day length to within two minutes', () => {
    const { sunrise, sunset } = sunTimes(172, 49, 0, 0);
    const dayLengthMinutes = (sunset - sunrise) * 60;
    expect(Math.abs(dayLengthMinutes - (16 * 60 + 12.2))).toBeLessThanOrEqual(2);
  });

  it('shifts with the clock offset the hours are read in', () => {
    const universal = sunTimes(1, -26, 28, 0);
    const local = sunTimes(1, -26, 28, 2);
    expect(local.sunrise - universal.sunrise).toBeCloseTo(2, 5);
  });
});
