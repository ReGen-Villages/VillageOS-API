import { describe, it, expect } from 'vitest';
import { GEOJSON_DRAWN_IN } from './geoJsonDrawing';
import { WIDGET_TYPES } from './widgetTypes';

describe('the types of widget', () => {
  it('are every type the table of GeoJSON drawing lists, which the compiler keeps complete, and no other', () => {
    expect([...WIDGET_TYPES].sort()).toEqual(Object.keys(GEOJSON_DRAWN_IN).sort());
  });
});
