import { describe, it, expect, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import { LoginForm } from './LoginForm';

vi.mock('../../stores/themeStore', () => ({
  useThemeStore: <T,>(selector: (s: { theme: 'light' | 'dark'; toggle: () => void }) => T) =>
    selector({ theme: 'light', toggle: () => {} }),
}));

const signIn = {
  onLogin: vi.fn(async () => {}),
  error: null,
  loading: false,
};

// The sidebar footer carries the theme switch on every signed-in page; the screens before
// sign-in are the only ones a person cannot switch from, and they must follow the theme for
// the switch to show anything.
describe('LoginForm', () => {
  it('offers the theme switch on the sign-in form', () => {
    render(<LoginForm {...signIn} availableModels={null} />);
    expect(screen.getByTestId('theme-toggle')).not.toBeNull();
  });

  it('signs in with the name and the password typed', () => {
    const onLogin = vi.fn(async () => {});
    render(<LoginForm {...signIn} onLogin={onLogin} availableModels={null} />);
    fireEvent.change(screen.getByLabelText('Username'), { target: { value: 'gardener' } });
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'a password' } });
    fireEvent.submit(screen.getByLabelText('Password'));
    expect(onLogin).toHaveBeenCalledWith('gardener', 'a password');
  });

  it('offers the theme switch on the model list', () => {
    render(
      <LoginForm
        {...signIn}
        onSelectModel={vi.fn(async () => {})}
        availableModels={[{ Id: 'a', Name: 'Catchments' }]}
      />,
    );
    expect(screen.getByTestId('theme-toggle')).not.toBeNull();
  });

  it('asks for a model and says nothing of seeds, and a choice names the model', () => {
    const onSelectModel = vi.fn(async () => {});
    const onCancel = vi.fn();
    render(
      <LoginForm
        {...signIn}
        onSelectModel={onSelectModel}
        onCancel={onCancel}
        availableModels={[{ Id: 'model-1', Name: 'Catchments' }, { Id: 'model-2', Name: 'Springs' }]}
      />,
    );

    expect(screen.getByText('Choose a model')).toBeInTheDocument();
    expect(screen.queryByText(/seed/i)).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Springs' }));
    expect(onSelectModel).toHaveBeenCalledWith('model-2');
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(onCancel).toHaveBeenCalledTimes(1);
  });

  it('follows the theme instead of fixing a dark background', () => {
    const { container } = render(<LoginForm {...signIn} availableModels={null} />);
    const root = container.firstElementChild as HTMLElement;
    expect(root.className).toMatch(/dark:bg-/);
    expect(root.className).not.toMatch(/bg-gray-900/);
  });
});
