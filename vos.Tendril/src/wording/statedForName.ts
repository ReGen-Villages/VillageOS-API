export function statedForName<T>(stated: Readonly<Record<string, T>> | undefined, held: unknown): T | undefined {
  const name = String(held);
  return stated !== undefined && Object.hasOwn(stated, name) ? stated[name] : undefined;
}
