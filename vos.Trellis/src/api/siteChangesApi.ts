import { apiClient } from './client';
import { refusalFrom } from './refusals';
import type { StudyEdit } from '../study/editsPerPause';

/** On this host by default, so a change crosses no origin. */
const intakeAddress = () => ((import.meta.env.VITE_SITE_CHANGES_URL as string | undefined) || '/intake').replace(/\/$/, '');

export const siteChangesApi = {
  send: async (siteId: string, changes: readonly StudyEdit[]): Promise<void> => {
    const token = await apiClient.ensureToken();
    const response = await fetch(`${intakeAddress()}/sites/${siteId}/changes`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` },
      body: JSON.stringify({ changes }),
    });
    if (!response.ok) throw await refusalFrom(response);
  },
};
