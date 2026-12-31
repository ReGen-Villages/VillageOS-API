import { useTranslation } from 'react-i18next';
import type { PropertyVersionsResponse } from '@tendril-ui/tendril';

export function HistoryHolder({ versions }: { versions: PropertyVersionsResponse }) {
  const { t } = useTranslation();
  const holder = versions.HeldBy;
  if (holder === undefined || holder.Id === versions.ObjectId) return null;
  return <p className="text-xs text-zinc-500 mb-2">{t('temporal.historyOfTheKind', { kind: holder.Name })}</p>;
}
