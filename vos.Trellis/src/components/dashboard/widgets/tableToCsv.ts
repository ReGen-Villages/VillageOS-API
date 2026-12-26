import { statedForName, type TableColumn } from '@tendril-ui/tendril';
import type { Row } from '@tendril-ui/tendril';
import { rowLabel } from './rowLabel';

/** A number is written as a number, not as the table draws it, because a spreadsheet cannot sum "45%" or
 *  "1,234". Line endings and quoting follow what every spreadsheet reads without being asked. */
export function tableToCsv(columns: TableColumn[], rows: Row[], language: string): string {
  const lines = [columns.map((column) => cell(column.label))];
  for (const row of rows) lines.push(columns.map((column) => cell(shownCell(row, column, language))));
  return lines.map((line) => line.join(',') + '\r\n').join('');
}

export function shownCell(row: Row, column: Pick<TableColumn, 'key' | 'wordingKey' | 'reads' | 'fill'>, language: string): unknown {
  const held = row[column.key];
  const worded = column.wordingKey === undefined
    ? statedForName(column.reads, held) ?? held
    : rowLabel(row, column.key, column.wordingKey, language);
  return column.fill === undefined ? worded : filled(String(worded ?? ''), row, column.fill);
}

function filled(text: string, row: Row, fill: NonNullable<TableColumn['fill']>): string {
  const value = row[fill.key];
  if (value !== null && value !== undefined && String(value) !== '') return text.split(fill.words).join(String(value));
  return text.split(` ${fill.words}`).join('').split(fill.words).join('');
}

function cell(value: unknown): string {
  if (value === null || value === undefined) return '';
  if (typeof value === 'number') return String(value);
  const text = String(value);
  return /[",\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
}

/** The file a table downloads as, named after the table in words a file system takes. */
export function csvFileName(title: string | undefined): string {
  const words = (title ?? '')
    .toLowerCase()
    .replace(/[^\p{L}\p{N}]+/gu, '-')
    .replace(/^-+|-+$/g, '');
  return `${words || 'table'}.csv`;
}
