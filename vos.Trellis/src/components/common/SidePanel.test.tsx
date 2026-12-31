import { describe, it, expect } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { SidePanel } from './SidePanel';

const LABELS = { expand: 'Show it', collapse: 'Hide it', resize: 'Drag to resize it' };
const BOUNDS = { initial: 240, min: 160, max: 600 };

function panel(side: 'start' | 'end') {
  return render(
    <div>
      <SidePanel side={side} bounds={BOUNDS} labels={LABELS} name="The panel">
        <p>what it holds</p>
      </SidePanel>
    </div>,
  );
}

describe('SidePanel', () => {
  it('says what it holds, so a page carrying three of these is three a reader can tell apart', () => {
    panel('start');

    expect(screen.getByRole('heading', { name: 'The panel' })).toBeInTheDocument();
  });

  it('drops the heading with the body, a rail having no room for it', () => {
    panel('start');

    fireEvent.click(screen.getByRole('button', { name: 'Hide it' }));

    expect(screen.queryByRole('heading', { name: 'The panel' })).toBeNull();
  });

  it('folds to a rail and leaves the control that opens it again on that rail', () => {
    panel('start');

    fireEvent.click(screen.getByRole('button', { name: 'Hide it' }));

    expect(screen.queryByText('what it holds')).toBeNull();
    expect(screen.getByRole('button', { name: 'Show it' })).toBeInTheDocument();
  });

  it('takes the separator away with the panel, there being no handle left to drag', () => {
    panel('start');

    expect(screen.getByRole('separator', { name: 'Drag to resize it' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Hide it' }));
    expect(screen.queryByRole('separator')).toBeNull();
  });

  // Against the window frame, dragging the handle does nothing anybody wanted.
  it('puts the separator on the side facing the work, whichever side the panel stands on', () => {
    const { unmount } = panel('start');
    const atTheStart = screen.getByRole('complementary', { name: 'The panel' });
    expect(atTheStart.nextElementSibling).toBe(screen.getByRole('separator'));
    unmount();

    panel('end');
    const atTheEnd = screen.getByRole('complementary', { name: 'The panel' });
    expect(atTheEnd.previousElementSibling).toBe(screen.getByRole('separator'));
  });

  it('Bug 10885: turns its border and its fold arrow with the page\'s direction', () => {
    panel('start');

    expect(screen.getByRole('complementary', { name: 'The panel' })).toHaveClass('md:border-e');
    expect(screen.getByRole('button', { name: 'Hide it' }).firstElementChild).toHaveClass('rtl:-scale-x-100');
  });

  it('shows the controls a caller puts beside the fold control, and folds them away with the body', () => {
    render(
      <SidePanel side="end" bounds={BOUNDS} labels={LABELS} name="The panel" headerControls={<button type="button">Close</button>}>
        <p>what it holds</p>
      </SidePanel>,
    );

    expect(screen.getByRole('button', { name: 'Close' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Hide it' }));
    expect(screen.queryByRole('button', { name: 'Close' })).toBeNull();
  });

  // jsdom lays nothing out, so these read the classes the panel is drawn with.
  describe('on a screen narrower than a tablet', () => {
    it.each(['start', 'end'] as const)('a panel at the %s takes the full width and a bounded height, and becomes a column from a tablet up', (side) => {
      panel(side);
      const aside = screen.getByRole('complementary', { name: 'The panel' });
      const classes = aside.className.split(/\s+/);

      expect(classes).toContain('w-full');
      expect(classes.some((name) => /^max-h-/.test(name))).toBe(true);
      expect(classes).toContain('md:max-h-none');
      expect(classes.some((name) => /^md:w-/.test(name))).toBe(true);
      expect(aside.style.width, 'a dragged width set inline would beat w-full on a phone').toBe('');
    });

    it('stays a full-width bar when folded, a narrow rail being a sliver across a stacked page', () => {
      panel('start');

      fireEvent.click(screen.getByRole('button', { name: 'Hide it' }));
      const classes = screen.getByRole('complementary', { name: 'The panel' }).className.split(/\s+/);

      expect(classes).toContain('w-full');
      expect(classes).toContain('md:w-9');
      expect(classes).not.toContain('w-9');
    });

    it('hides the resize handle, there being no width to drag in a stack', () => {
      panel('start');

      expect(screen.getByRole('separator').className.split(/\s+/)).toEqual(expect.arrayContaining(['hidden', 'md:block']));
    });
  });
});
