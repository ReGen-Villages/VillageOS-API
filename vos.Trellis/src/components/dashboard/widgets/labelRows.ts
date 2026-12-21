/** The row of each label, counted upward from nought: the lowest in which it touches no label left of it. */
export function rowsWithoutOverlap(labels: { middle: number; width: number }[]): number[] {
  const rows = labels.map(() => 0);
  const rightEdgeOfRow: number[] = [];
  const fromLeftToRight = labels.map((label, at) => ({ ...label, at })).sort((one, other) => one.middle - other.middle);
  for (const { middle, width, at } of fromLeftToRight) {
    const free = rightEdgeOfRow.findIndex((edge) => edge <= middle - width / 2);
    const row = free === -1 ? rightEdgeOfRow.length : free;
    rightEdgeOfRow[row] = middle + width / 2;
    rows[at] = row;
  }
  return rows;
}
