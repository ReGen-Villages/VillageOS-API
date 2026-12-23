import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, render, screen } from '@testing-library/react';
import i18n from '../i18n';
import { installResizeObserverDouble } from '../testResizeObserver';
import { PageFromTheChat } from './PageFromTheChat';
import { handedForTheRecordedPage, recordedPage } from './testRecordedPage';

interface Sent {
  jsonrpc: string;
  id?: number;
  method?: string;
  params?: Record<string, unknown>;
  result?: unknown;
}

describe('the view a chat application opens', () => {
  const posted = vi.fn<(message: Sent, target: string) => void>();

  let observer: ReturnType<typeof installResizeObserverDouble>;

  beforeEach(() => {
    observer = installResizeObserverDouble();
    posted.mockReset();
    vi.spyOn(window.parent, 'postMessage').mockImplementation(posted as unknown as typeof window.postMessage);
  });

  afterEach(async () => {
    vi.restoreAllMocks();
    observer.restore();
    document.documentElement.classList.remove('dark');
    await act(() => i18n.changeLanguage('en'));
  });

  const sent = () => posted.mock.calls.map(([message]) => message);
  const sentAs = (method: string) => sent().filter((message) => message.method === method);

  const hears = (message: object, source: Window | null = window.parent) =>
    act(async () => {
      window.dispatchEvent(new MessageEvent('message', { data: { jsonrpc: '2.0', ...message }, source }));
    });

  const isGiven = (result: object) => hears({ method: 'ui/notifications/tool-result', params: result });

  it('asks to be connected, and says that it is ready once the application has answered', async () => {
    render(<PageFromTheChat />);
    const [asked] = sentAs('ui/initialize');
    expect(asked.params).toMatchObject({ protocolVersion: '2026-01-26' });
    expect(sentAs('ui/notifications/initialized')).toHaveLength(0);

    await hears({ id: asked.id, result: { hostContext: { theme: 'dark' } } });

    expect(sentAs('ui/notifications/initialized')).toHaveLength(1);
    expect(document.documentElement).toHaveClass('dark');
  });

  it('draws the page it is handed and tells the application how large it is', async () => {
    render(<PageFromTheChat />);

    await isGiven({ content: [], structuredContent: handedForTheRecordedPage([recordedPage.scopes[0].id]) });

    expect(await screen.findByRole('heading', { name: recordedPage.scopes[0].name })).toBeInTheDocument();
    act(() => observer.report({ width: 640, height: 479.5 }));
    expect(sentAs('ui/notifications/size-changed').at(-1)!.params).toEqual({ width: 640, height: 480 });
  });

  it('says that the page is not drawn where the tool answered in words alone', async () => {
    render(<PageFromTheChat />);

    await isGiven({ content: [{ type: 'text', text: '{"readings":[],"notDrawn":"This page is too large to draw in the chat."}' }] });

    expect(screen.getByText('This page is not drawn here. Ask the assistant, or open the page in the console.')).toBeInTheDocument();
  });

  it('follows the theme of the application when it changes', async () => {
    render(<PageFromTheChat />);

    await hears({ method: 'ui/notifications/host-context-changed', params: { theme: 'dark' } });
    expect(document.documentElement).toHaveClass('dark');

    await hears({ method: 'ui/notifications/host-context-changed', params: { theme: 'light' } });
    expect(document.documentElement).not.toHaveClass('dark');
  });

  it('answers a request of the application, which waits for it before it closes the view', async () => {
    render(<PageFromTheChat />);

    await hears({ id: 7, method: 'ui/resource-teardown', params: {} });

    expect(sent()).toContainEqual({ jsonrpc: '2.0', id: 7, result: {} });
  });

  it('takes a page from nobody but the application that opened it', async () => {
    render(<PageFromTheChat />);

    await hears({
      method: 'ui/notifications/tool-result',
      params: { structuredContent: handedForTheRecordedPage([recordedPage.scopes[0].id]) },
    }, null);

    expect(screen.queryByRole('heading')).not.toBeInTheDocument();
  });
});
