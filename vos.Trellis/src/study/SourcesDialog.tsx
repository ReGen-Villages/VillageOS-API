import type { ListedSource } from './sourcesAndCredits';

export function SourcesDialog(props: {
  sources: readonly ListedSource[];
  lookups: readonly ListedSource[];
  basemaps: readonly ListedSource[];
  onClose: () => void;
}) {
  void props;
  return null;
}
