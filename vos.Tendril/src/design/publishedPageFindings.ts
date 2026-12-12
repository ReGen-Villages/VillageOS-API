import type { DesignFinding } from './designFindings';

export interface PublishedPage {
  id: string;
  name: string;
  title?: string;
  /** Whether the designer or an assistant published it; a page without the mark is the seed's. */
  designed: boolean;
}

/** The designer checks a page on every edit under its current name and title, so these rules, which hold only
 *  for the name a page is about to be published under, are kept out of that check. */
export function checkAgainstPublishedPages(name: string, title: string | undefined, pages: readonly PublishedPage[], replaced?: string): DesignFinding[] {
  const findings: DesignFinding[] = [];
  const replacedPage = replaced === undefined ? undefined : pages.find((page) => page.id === replaced);
  if (replacedPage && !replacedPage.designed) findings.push({ severity: 'refusal', code: 'replacesAPageTheSeedPublished', named: replacedPage.name });

  const asked = [name, title].filter((word): word is string => !!word);
  for (const page of pages) {
    if (page.id === replaced) continue;
    if (asked.includes(page.name) || (!!page.title && asked.includes(page.title))) findings.push({ severity: 'refusal', code: 'nameOrTitleHeldByAPage', named: page.name });
  }
  return findings;
}
