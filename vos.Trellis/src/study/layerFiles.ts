/** Every shape of one name, since the documents route keeps every shape bearing a chosen name. */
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

/** A shape with no name is left out, because the documents route takes a kind by feature name. */
export function layerFileRead(key: string, file: File, shapeNames: readonly (string | null)[]): LayerFile {
  const named = shapeNames.filter((name): name is string => name !== null && name.trim().length > 0);
  return {
    key,
    file,
    features: [...new Set(named)].map((name) => ({ name, kind: null })),
    unnamedShapes: named.length < shapeNames.length,
    documentId: null,
  };
}

export function kindChosen(files: readonly LayerFile[], key: string, featureName: string, kind: string): LayerFile[] {
  return files.map((file) =>
    file.key !== key || file.documentId !== null
      ? file
      : { ...file, features: file.features.map((feature) => (feature.name === featureName ? { ...feature, kind } : feature)) },
  );
}

export function readyToSend(file: LayerFile): boolean {
  return file.documentId === null && file.features.length > 0 && file.features.every((feature) => feature.kind !== null);
}

export function chosenKinds(file: LayerFile): Record<string, string> {
  return Object.fromEntries(file.features.flatMap((feature) => (feature.kind === null ? [] : [[feature.name, feature.kind]])));
}

export function fileSent(files: readonly LayerFile[], key: string, documentId: string): LayerFile[] {
  return files.map((file) => (file.key === key ? { ...file, documentId } : file));
}

export function fileRemoved(files: readonly LayerFile[], key: string): LayerFile[] {
  return files.filter((file) => file.key !== key);
}
