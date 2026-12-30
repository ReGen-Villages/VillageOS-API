import type { Row } from '../api/dashboardApi';
import type { TableColumn } from '../types/dashboard';

export function filledCell(text: string, row: Row, fill: NonNullable<TableColumn['fill']>): string {
  const value = row[fill.key];
  if (value !== null && value !== undefined && String(value) !== '') return text.split(fill.words).join(String(value));
  return text.split(` ${fill.words}`).join('').split(fill.words).join('');
}
