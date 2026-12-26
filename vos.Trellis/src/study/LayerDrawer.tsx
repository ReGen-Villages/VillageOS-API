import { useTranslation } from 'react-i18next';
import { formatNumber } from '../components/dashboard/widgets/format';
import type { FeatureFigure, KindFeatures, ThemeKinds } from './layerKindsAndFeatures';
import { TabbedDrawer } from './TabbedDrawer';

const TAB_LABELS = {
  explain: 'study.drawer.explain',
  layers: 'study.drawer.layers',
  numbers: 'study.drawer.numbers',
} as const;
type Tab = keyof typeof TAB_LABELS;
const TABS = Object.keys(TAB_LABELS) as Tab[];

export function LayerDrawer({
  title,
  subtitle,
  themes,
  features,
  hiddenKinds,
  onKindShown,
  onKindHovered,
  kindLabel,
}: {
  title: string;
  subtitle: string | null;
  themes: readonly ThemeKinds[];
  features: readonly KindFeatures[];
  hiddenKinds: ReadonlySet<string>;
  onKindShown: (kind: string, shown: boolean) => void;
  onKindHovered: (kind: string | null) => void;
  kindLabel: (kind: string) => string;
}) {
  const { t } = useTranslation();

  return (
    <TabbedDrawer tabs={TABS.map((key) => ({ key, label: t(TAB_LABELS[key]) }))} startsOpen>
      {(tab) => (
          <>
            {tab === 'explain' && (
              <>
                <h2 className="font-semibold">{title}</h2>
                {subtitle !== null && <p className="mt-1 text-zinc-600 dark:text-zinc-300">{subtitle}</p>}
              </>
            )}
            {tab === 'layers' &&
              themes.map((group) => {
                const name = group.theme ?? t('study.drawer.noTheme');
                return (
                  <fieldset key={name} aria-label={name} className="mb-2">
                    <legend className="font-semibold">{name}</legend>
                    {group.kinds.map((kind) => (
                      <label
                        key={kind.id || kind.name}
                        className="flex items-center gap-2"
                        onMouseEnter={() => onKindHovered(kind.name)}
                        onMouseLeave={() => onKindHovered(null)}
                      >
                        <input
                          type="checkbox"
                          aria-label={kindLabel(kind.name)}
                          checked={!hiddenKinds.has(kind.name)}
                          onChange={(event) => onKindShown(kind.name, event.target.checked)}
                        />
                        <span aria-hidden="true" className="inline-block h-3 w-3 rounded-sm" style={{ background: kind.colour ?? undefined }} />
                        <span>{kindLabel(kind.name)}</span>
                      </label>
                    ))}
                  </fieldset>
                );
              })}
            {tab === 'numbers' && features.length === 0 && <p className="text-zinc-600 dark:text-zinc-300">{t('study.drawer.noLayerYet')}</p>}
            {tab === 'numbers' &&
              features.map((group) => (
                <section key={group.kind} aria-label={kindLabel(group.kind)} className="mb-2">
                  <h3 className="font-semibold">{kindLabel(group.kind)}</h3>
                  <ul>
                    {group.features.map((feature) => (
                      <li key={feature.id} aria-label={feature.name} className="mt-1">
                        <span>{feature.name}</span>
                        {feature.figures.length === 0 ? (
                          <span className="ml-2 text-zinc-600 dark:text-zinc-300">{t('study.drawer.notYet')}</span>
                        ) : (
                          <dl className="ml-2 grid grid-cols-[auto_auto] gap-x-2 text-xs">
                            {feature.figures.map((figure) => (
                              <Figure key={figure.key} figure={figure} />
                            ))}
                          </dl>
                        )}
                      </li>
                    ))}
                  </ul>
                </section>
              ))}
          </>
      )}
    </TabbedDrawer>
  );
}

function Figure({ figure }: { figure: FeatureFigure }) {
  const { t } = useTranslation();
  const shown =
    typeof figure.value === 'boolean'
      ? t(figure.value ? 'study.drawer.yes' : 'study.drawer.no')
      : [formatNumber(figure.value), figure.unit].filter(Boolean).join(' ');
  return (
    <>
      <dt>{figure.label}</dt>
      <dd>{shown}</dd>
    </>
  );
}
