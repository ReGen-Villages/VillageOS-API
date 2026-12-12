import { describe, it, expect } from 'vitest';
import { render, screen } from '@testing-library/react';
import { OutsideEditorLinks } from './OutsideEditorLinks';

describe('the links to the pages that edit a Thing', () => {
  it('each open the page\'s address in a new tab that cannot reach the console', () => {
    render(<OutsideEditorLinks links={[
      { pageId: 'SpringLedger', page: 'Spring ledger', address: '/springs/spring%20one' },
      { pageId: 'ReservoirLedger', page: 'Reservoir ledger', address: '/reservoirs/spring%20one' },
    ]} />);

    const link = screen.getByRole('link', { name: 'Open in Spring ledger' });
    expect(link).toHaveAttribute('href', '/springs/spring%20one');
    expect(link).toHaveAttribute('target', '_blank');
    expect(link).toHaveAttribute('rel', 'noopener noreferrer');
    expect(screen.getByRole('link', { name: 'Open in Reservoir ledger' })).toHaveAttribute('href', '/reservoirs/spring%20one');
  });

  it('draw nothing for a Thing with no such page', () => {
    const { container } = render(<OutsideEditorLinks links={[]} />);

    expect(container).toBeEmptyDOMElement();
  });
});
