import type { KindFeatures, ThemeKinds } from './layerKindsAndFeatures';

export function LayerDrawer(props: {
  title: string;
  subtitle: string | null;
  themes: readonly ThemeKinds[];
  features: readonly KindFeatures[];
  hiddenKinds: ReadonlySet<string>;
  onKindShown: (kind: string, shown: boolean) => void;
  onKindHovered: (kind: string | null) => void;
  kindLabel: (kind: string) => string;
}) {
  void props;
  return null;
}
