import {
  BINDS_PREDICATE_NAME, statedProperties, wordingIn, wordsInLanguage, type ModelIndex, type VosThing,
} from '@tendril-ui/tendril';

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

const PLACE_OF_THE_IDENTIFIER = '{id}';
const SPACE_OR_CONTROL_CHARACTER = /[\s\p{Cc}]/u;
const UNDER_THE_BROKERS_OWN_PATH = /^\/api(?:[/?#]|$)/i;

/** Judged here as well as by the seed validator, because a model can be written without it and a browser
 *  reads a tab, a line break or a backslash in a path in ways that reach another host. */
export function addressIsAccepted(address: unknown): address is string {
  return typeof address === 'string'
    && address.startsWith('/')
    && !address.startsWith('//')
    && !address.includes('\\')
    && !SPACE_OR_CONTROL_CHARACTER.test(address)
    && !UNDER_THE_BROKERS_OWN_PATH.test(address)
    && address.includes(PLACE_OF_THE_IDENTIFIER);
}

export function outsideEditorsIn(index: ModelIndex): OutsideEditors {
  const bindsId = index.predicateNameToId.get(BINDS_PREDICATE_NAME);
  const boundTo = (roleId: string) =>
    (bindsId ? index.relationshipsByPredicate.get(bindsId) : undefined)?.find((binding) => binding.SubjectId === roleId)?.TargetId;
  const kindsOf = (thingId: string) => index.isParents.get(thingId) ?? [];
  const pageKindId = boundTo(OUTSIDE_EDITOR_ROLE.Page);
  const relatedToPages = index.relationshipsByPredicate.get(boundTo(OUTSIDE_EDITOR_ROLE.EditedIn) ?? '') ?? [];
  const isAPage = (thingId: string, seen = new Set<string>()): boolean => kindsOf(thingId).some((kindId) => {
    if (kindId === pageKindId) return true;
    if (seen.has(kindId)) return false;
    seen.add(kindId);
    return isAPage(kindId, seen);
  });
  return {
    kindsOf,
    pagesOf: (kindId) => relatedToPages
      .filter((related) => related.SubjectId === kindId && isAPage(related.TargetId))
      .flatMap((related) => index.byId.get(related.TargetId) ?? []),
  };
}

function pagesOfTheNearestKinds(thingId: string, model: OutsideEditors, seen: Set<string>): VosThing[] {
  return model.kindsOf(thingId).flatMap((kindId) => {
    if (seen.has(kindId)) return [];
    seen.add(kindId);
    const pages = model.pagesOf(kindId);
    return pages.length > 0 ? pages : pagesOfTheNearestKinds(kindId, model, seen);
  });
}

export function outsideEditorLinks(thingId: string, model: OutsideEditors, language: string): OutsideEditorLink[] {
  const pages = new Map(pagesOfTheNearestKinds(thingId, model, new Set([thingId])).map((page) => [page.Id, page]));
  return [...pages.values()].flatMap((page) => {
    const stated = statedProperties(page);
    if (!addressIsAccepted(stated.address)) return [];
    return [{
      pageId: page.Id,
      page: wordsInLanguage(wordingIn(stated.wording) ?? undefined, language) ?? page.Name,
      address: stated.address.replaceAll(PLACE_OF_THE_IDENTIFIER, encodeURIComponent(thingId)),
    }];
  });
}
