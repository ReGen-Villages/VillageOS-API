import { useTranslation } from 'react-i18next';
import type { OutsideEditorLink } from '../../api/outsideEditors';

export function OutsideEditorLinks({ links }: { links: OutsideEditorLink[] }) {
  const { t } = useTranslation();
  return links.map((link) => (
    <a
      key={link.pageId}
      href={link.address}
      target="_blank"
      rel="noopener noreferrer"
      className="block truncate text-xs text-blue-600 dark:text-blue-400 hover:underline"
    >
      {t('common.openIn', { page: link.page })}
    </a>
  ));
}
