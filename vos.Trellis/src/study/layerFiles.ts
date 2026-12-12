interface LayerFeature {
  readonly name: string;
  readonly kind: string | null;
}

export interface LayerFile {
  readonly key: string;
  readonly file: File;
  readonly features: readonly LayerFeature[];
  readonly unnamedShapes: boolean;
  readonly documentId: string | null;
}

export function layerFileRead(_key: string, _file: File, _shapeNames: readonly (string | null)[]): LayerFile {
  throw new Error('Not built yet.');
}

export function kindChosen(_files: readonly LayerFile[], _key: string, _featureName: string, _kind: string): LayerFile[] {
  throw new Error('Not built yet.');
}

export function readyToSend(_file: LayerFile): boolean {
  throw new Error('Not built yet.');
}

export function chosenKinds(_file: LayerFile): Record<string, string> {
  throw new Error('Not built yet.');
}

export function fileSent(_files: readonly LayerFile[], _key: string, _documentId: string): LayerFile[] {
  throw new Error('Not built yet.');
}

export function fileRemoved(_files: readonly LayerFile[], _key: string): LayerFile[] {
  throw new Error('Not built yet.');
}
