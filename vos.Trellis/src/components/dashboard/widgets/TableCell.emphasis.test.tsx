import { describe, it, expect } from 'vitest';
import { render } from '@testing-library/react';
import type { Row, TableColumn } from '@tendril-ui/tendril';
import '../../../i18n';
import { TableCell } from './DataTable';

const advice: Omit<TableColumn, 'label'> = {
  key: 'recommendation',
  render: 'emphasis',
  fill: { words: 'name of location', key: 'division' },
};

const received =
  'In the area you have selected name of location water scarcity is classified as **very low** or non-existent '
  + 'according to the information that is available to this tool.';

function drawn(row: Row, column = advice) {
  return render(<TableCell row={row} column={column} />).container;
}

describe('a column drawn with emphasis', () => {
  it('draws the text between ** in bold and the graded area in place of the words that stand for it', () => {
    const cell = drawn({ recommendation: received, division: 'Calvados' });

    expect(cell.textContent).toBe(
      'In the area you have selected Calvados water scarcity is classified as very low or non-existent '
      + 'according to the information that is available to this tool.');
    expect([...cell.querySelectorAll('strong')].map((bold) => bold.textContent)).toEqual(['very low']);
  });

  it('removes the words that stand for the graded area where the row has none', () => {
    const cell = drawn({ recommendation: received });

    expect(cell.textContent).toBe(
      'In the area you have selected water scarcity is classified as very low or non-existent '
      + 'according to the information that is available to this tool.');
  });

  it('draws every other character as text, a lone ** and markup included', () => {
    const cell = drawn({ recommendation: 'Rated **high** <b>here</b> and ** after' }, { key: 'recommendation', render: 'emphasis' });

    expect(cell.textContent).toBe('Rated high <b>here</b> and ** after');
    expect([...cell.querySelectorAll('strong')].map((bold) => bold.textContent)).toEqual(['high']);
    expect(cell.querySelector('b')).toBeNull();
  });
});
