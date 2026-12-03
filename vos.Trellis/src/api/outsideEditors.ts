import type { ModelIndex, VosThing } from '@tendril-ui/tendril';

/** Each identifier is the version 5 identifier of the role's word, which the seed validator reads too. */
export const OUTSIDE_EDITOR_ROLE = {
  Page: '9d4aceeb-bc22-5856-b01d-d74962dd4196',
  EditedIn: 'be2d4b93-7b20-580d-a3f8-d587b2149ac3',
} as const;

export interface OutsideEditorLink {
  pageId: string;
  page: string;
  address: string;
}

export interface OutsideEditors {
  kindsOf(thingId: string): string[];
  pagesOf(kindId: string): VosThing[];
}

export function addressIsAccepted(address: unknown): address is string {
  void address;
  return false;
}

export function outsideEditorsIn(index: ModelIndex): OutsideEditors {
  void index;
  return { kindsOf: () => [], pagesOf: () => [] };
}

export function outsideEditorLinks(thingId: string, model: OutsideEditors, language: string): OutsideEditorLink[] {
  void thingId; void model; void language;
  return [];
}
