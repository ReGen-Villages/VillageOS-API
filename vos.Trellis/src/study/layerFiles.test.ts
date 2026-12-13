import { describe, expect, it } from 'vitest';
import { chosenKinds, fileRemoved, fileSent, kindChosen, layerFileRead, readyToSend } from './layerFiles';

const LAYERS = new File(['{}'], 'layers.geojson');
const read = () => layerFileRead('file-1', LAYERS, ['Upper catchment', 'Tree belt', 'Upper catchment', null]);
const bothChosen = () =>
  kindChosen(kindChosen([read()], 'file-1', 'Upper catchment', 'kind-flood'), 'file-1', 'Tree belt', 'kind-tree');

describe('a layer file read for its features', () => {
  it('starts every feature with no kind, one feature for each name however many shapes bear it', () => {
    expect(read().features).toEqual([
      { name: 'Upper catchment', kind: null },
      { name: 'Tree belt', kind: null },
    ]);
  });

  it('leaves out a shape with no name, since no kind can be chosen for it, and says one was left out', () => {
    expect(read().unnamedShapes).toBe(true);
    expect(layerFileRead('file-2', LAYERS, ['Tree belt', '  ']).features).toEqual([{ name: 'Tree belt', kind: null }]);
    expect(layerFileRead('file-3', LAYERS, ['Tree belt']).unnamedShapes).toBe(false);
  });
});

describe('sending a layer file', () => {
  it('is not ready until every feature has a kind', () => {
    const oneChosen = kindChosen([read()], 'file-1', 'Upper catchment', 'kind-flood');

    expect(readyToSend(read())).toBe(false);
    expect(readyToSend(oneChosen[0])).toBe(false);
    expect(readyToSend(bothChosen()[0])).toBe(true);
  });

  it('is never ready for a file holding no named feature', () => {
    expect(readyToSend(layerFileRead('file-2', LAYERS, [null]))).toBe(false);
  });

  it('sends the kind chosen last for each feature', () => {
    const changed = kindChosen(bothChosen(), 'file-1', 'Upper catchment', 'kind-protected');

    expect(chosenKinds(changed[0])).toEqual({ 'Upper catchment': 'kind-protected', 'Tree belt': 'kind-tree' });
  });

  it('changes a kind only in the file named', () => {
    const files = [read(), layerFileRead('file-2', new File(['<kml/>'], 'paths.kml'), ['Upper catchment'])];

    const changed = kindChosen(files, 'file-2', 'Upper catchment', 'kind-flood');

    expect(changed[0].features[0].kind).toBeNull();
    expect(changed[1].features[0].kind).toBe('kind-flood');
  });

  it('changes no kind of a file already sent, since no route changes a stored feature', () => {
    const sent = fileSent(bothChosen(), 'file-1', 'document-1');

    expect(sent[0].documentId).toBe('document-1');
    expect(readyToSend(sent[0])).toBe(false);
    expect(kindChosen(sent, 'file-1', 'Tree belt', 'kind-flood')[0].features).toEqual(sent[0].features);
  });
});

describe('removing a layer file', () => {
  it('leaves none of its features and keeps the other files', () => {
    const files = [read(), layerFileRead('file-2', new File(['<kml/>'], 'paths.kml'), ['Track'])];

    const left = fileRemoved(files, 'file-1');

    expect(left.map((file) => file.key)).toEqual(['file-2']);
    expect(left.flatMap((file) => file.features.map((feature) => feature.name))).toEqual(['Track']);
  });
});
