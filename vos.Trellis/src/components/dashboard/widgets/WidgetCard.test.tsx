import { describe, it, expect } from 'vitest';
import { render, screen } from '@testing-library/react';
import { WidgetCard } from './WidgetCard';

describe('WidgetCard', () => {
  it('shows the hint beside the title when the widget states one', () => {
    render(<WidgetCard title="Rows" hint="newest first">body</WidgetCard>);

    expect(screen.getByText('newest first')).toBeInTheDocument();
    expect(screen.getByRole('heading').textContent).toBe('Rowsnewest first');
  });

  it('keeps the gap between the title and the hint in a language read from right to left', () => {
    render(<WidgetCard title="Rows" hint="newest first">body</WidgetCard>);

    expect(screen.getByText('newest first')).toHaveClass('ms-2');
    expect(screen.getByText('newest first')).not.toHaveClass('ml-2');
  });

  it('shows the title alone when it states none', () => {
    render(<WidgetCard title="Rows">body</WidgetCard>);

    expect(screen.getByRole('heading').textContent).toBe('Rows');
  });

  it('stays inside the column it was given', () => {
    const { container } = render(<WidgetCard title="Rows">body</WidgetCard>);

    expect((container.firstElementChild as HTMLElement).className).toContain('min-w-0');
  });

  it('moves what sits beside the title onto a line of its own when the two do not fit', () => {
    render(<WidgetCard title="Accounts" right={<input aria-label="Search" />}>body</WidgetCard>);

    expect(screen.getByRole('heading').parentElement).toHaveClass('flex-wrap');
  });
});
