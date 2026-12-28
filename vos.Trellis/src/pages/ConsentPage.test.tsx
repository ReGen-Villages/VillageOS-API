import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

vi.mock('../api/consentApi', () => ({
  consentApi: { read: vi.fn(), answer: vi.fn() },
  sendBrowserTo: vi.fn(),
}));

import { ConsentPage } from './ConsentPage';
import { consentApi, sendBrowserTo, type WaitingRequest } from '../api/consentApi';

const RETURN_TO = 'https://application.example.org/back?code=c1';

function waiting(mayAllow: WaitingRequest['mayAllow'], asked: WaitingRequest['asked'] = 'write'): WaitingRequest {
  return { clientName: 'Field notes', asked, mayAllow };
}

function openFor(request: string) {
  render(
    <MemoryRouter initialEntries={[`/consent?request=${request}`]}>
      <ConsentPage />
    </MemoryRouter>,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(consentApi.answer).mockResolvedValue({ returnTo: RETURN_TO });
});

describe('ConsentPage', () => {
  it('reads the request the address names and shows the application by the name its administrator wrote', async () => {
    vi.mocked(consentApi.read).mockResolvedValue(waiting(['read', 'write']));

    openFor('r1');

    expect(await screen.findByText(/Field notes/)).toBeInTheDocument();
    expect(consentApi.read).toHaveBeenCalledWith('r1');
  });

  it('names the host of the page an application is described by beside its name', async () => {
    vi.mocked(consentApi.read).mockResolvedValue({ ...waiting(['read', 'write']), pageHost: 'chat.example' });

    openFor('r1');

    expect(await screen.findByTestId('page-host')).toHaveTextContent('chat.example');
    expect(screen.getByText(/Field notes/)).toBeInTheDocument();
  });

  it.each([
    ['registered with a secret', { pageHost: null }],
    ['asked about by a broker that sends no host', {}],
  ])('shows no host for an application %s', async (_, host) => {
    vi.mocked(consentApi.read).mockResolvedValue({ ...waiting(['read', 'write']), ...host } as WaitingRequest);

    openFor('r1');

    await screen.findByText(/Field notes/);
    expect(screen.queryByTestId('page-host')).toBeNull();
  });

  it('posts the choice made on Allow and sends the browser where the broker says', async () => {
    vi.mocked(consentApi.read).mockResolvedValue(waiting(['read', 'write']));
    openFor('r1');

    fireEvent.click(await screen.findByRole('radio', { name: 'Read and change' }));
    fireEvent.click(screen.getByRole('button', { name: 'Allow' }));

    await waitFor(() => expect(sendBrowserTo).toHaveBeenCalledWith(RETURN_TO));
    expect(consentApi.answer).toHaveBeenCalledWith('r1', 'write');
  });

  it('posts Read only when the person chooses it over the Read and change the application asked for', async () => {
    vi.mocked(consentApi.read).mockResolvedValue(waiting(['read', 'write']));
    openFor('r1');

    fireEvent.click(await screen.findByRole('radio', { name: 'Read only' }));
    fireEvent.click(screen.getByRole('button', { name: 'Allow' }));

    await waitFor(() => expect(consentApi.answer).toHaveBeenCalledWith('r1', 'read'));
  });

  it('shows the sentence the broker refused an answer with, and lets the person answer again', async () => {
    const sentence = 'The request ran out before it was answered';
    vi.mocked(consentApi.read).mockResolvedValue(waiting(['read', 'write']));
    vi.mocked(consentApi.answer).mockRejectedValue(new Error(sentence));
    openFor('r1');

    fireEvent.click(await screen.findByRole('button', { name: 'Allow' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(sentence);
    expect(sendBrowserTo).not.toHaveBeenCalled();
    expect(screen.getByRole('button', { name: 'Allow' })).toBeEnabled();
  });

  it('never offers Read and change to a person who may only allow reading', async () => {
    vi.mocked(consentApi.read).mockResolvedValue(waiting(['read']));
    openFor('r1');

    expect(await screen.findByRole('radio', { name: 'Read only' })).toBeInTheDocument();
    expect(screen.queryByRole('radio', { name: 'Read and change' })).toBeNull();

    fireEvent.click(screen.getByRole('button', { name: 'Allow' }));

    await waitFor(() => expect(consentApi.answer).toHaveBeenCalledWith('r1', 'read'));
  });

  it('posts a refusal on Refuse and sends the browser where the broker says', async () => {
    vi.mocked(consentApi.read).mockResolvedValue(waiting(['read', 'write']));
    openFor('r1');

    fireEvent.click(await screen.findByRole('button', { name: 'Refuse' }));

    await waitFor(() => expect(sendBrowserTo).toHaveBeenCalledWith(RETURN_TO));
    expect(consentApi.answer).toHaveBeenCalledWith('r1', 'refuse');
  });

  it('shows the sentence the broker answered a request it does not know with', async () => {
    const sentence = 'No request is waiting under that identifier; it was answered or it ran out';
    vi.mocked(consentApi.read).mockRejectedValue(new Error(sentence));

    openFor('r9');

    expect(await screen.findByRole('alert')).toHaveTextContent(sentence);
    expect(screen.queryByRole('button', { name: 'Allow' })).toBeNull();
  });
});
