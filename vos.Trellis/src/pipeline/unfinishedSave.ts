/** A save whose answer never arrived may have been written. Sent again with this, it writes into the same Things and
 *  still removes what the first one left to remove. */
export class UnfinishedSave {
  private readonly identifiers = new Map<string, string>();
  readonly toRemove = new Set<string>();

  identifierFor(part: string): string {
    const identifier = this.identifiers.get(part) ?? crypto.randomUUID();
    this.identifiers.set(part, identifier);
    return identifier;
  }
}
