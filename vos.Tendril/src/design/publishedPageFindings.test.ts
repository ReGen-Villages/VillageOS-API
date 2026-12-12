import { describe, it, expect } from 'vitest';
import { checkAgainstPublishedPages, type PublishedPage } from './publishedPageFindings';

const pages: PublishedPage[] = [
  { id: 'page-catchments', name: 'Catchments', title: 'Catchment overview', designed: false },
  { id: 'page-reservoirs', name: 'Reservoir watch', title: 'Reservoirs', designed: true },
  { id: 'page-springs', name: 'Springs', designed: true },
];

const codes = (name: string, title: string | undefined, replaced?: string) =>
  checkAgainstPublishedPages(name, title, pages, replaced).map((finding) => `${finding.severity}:${finding.code}:${finding.named}`);

describe('a new page', () => {
  it('is kept under a name and a title no page holds', () => {
    expect(codes('Arrays', 'Array overview')).toEqual([]);
  });

  it('is refused under the name of a published page, naming that page', () => {
    expect(codes('Reservoir watch', 'Levels')).toEqual(['refusal:nameOrTitleHeldByAPage:Reservoir watch']);
  });

  it('is refused under a name another page holds as its title', () => {
    expect(codes('Reservoirs', 'Levels')).toEqual(['refusal:nameOrTitleHeldByAPage:Reservoir watch']);
  });

  it('is refused with a title another page holds as its name or as its title', () => {
    expect(codes('Arrays', 'Springs')).toEqual(['refusal:nameOrTitleHeldByAPage:Springs']);
    expect(codes('Arrays', 'Catchment overview')).toEqual(['refusal:nameOrTitleHeldByAPage:Catchments']);
  });

  it('is refused once for a page that holds both its name and its title, and once for each page that holds one', () => {
    expect(codes('Reservoir watch', 'Reservoirs')).toEqual(['refusal:nameOrTitleHeldByAPage:Reservoir watch']);
    expect(codes('Springs', 'Catchment overview')).toEqual(['refusal:nameOrTitleHeldByAPage:Catchments', 'refusal:nameOrTitleHeldByAPage:Springs']);
  });

  it('with no title is not held by a page with no title', () => {
    expect(codes('Arrays', undefined)).toEqual([]);
    expect(codes('Arrays', '')).toEqual([]);
  });
});

describe('a page that replaces one', () => {
  it('keeps the name and the title of the page it replaces', () => {
    expect(codes('Reservoir watch', 'Reservoirs', 'page-reservoirs')).toEqual([]);
  });

  it('is refused with a title another page holds, naming that page', () => {
    expect(codes('Reservoir watch', 'Springs', 'page-reservoirs')).toEqual(['refusal:nameOrTitleHeldByAPage:Springs']);
  });

  it('is refused where the page it replaces is the seed’s, naming that page', () => {
    expect(codes('Catchments', 'Catchment overview', 'page-catchments')).toEqual(['refusal:replacesAPageTheSeedPublished:Catchments']);
  });
});
