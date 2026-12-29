import { apiClient } from './client';
import { refusalFrom } from './refusals';
import type { StudyEdit } from '../study/editsPerPause';

/** On this host by default, so a change crosses no origin. */
const intakeAddress = () => ((import.meta.env.VITE_SITE_CHANGES_URL as string | undefined) || '/intake').replace(/\/$/, '');

export const siteChangesApi = {
  send: (siteId: string, changes: readonly StudyEdit[]): Promise<void> =>
    posted(`/sites/${siteId}/changes`, { headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ changes }) }),

  askForPlaces: (siteId: string): Promise<void> => posted(`/sites/${siteId}/layout-request`),
};

async function posted(path: string, { headers, body }: { headers?: Record<string, string>; body?: string } = {}): Promise<void> {
  const token = await apiClient.ensureToken();
  const response = await fetch(`${intakeAddress()}${path}`, {
    method: 'POST',
    headers: { ...headers, Authorization: `Bearer ${token}` },
    body,
  });
  if (!response.ok) throw await refusalFrom(response);
}
