import { apiClient } from './client';
import { refusalFrom } from './refusals';
import type { StudyEdit } from '../study/editsPerPause';
import type { EntranceChange, MarkedEntrance } from '../study/entranceChanges';
import type { ZoneChange } from '../study/zoneChanges';

/** On this host by default, so a change crosses no origin. */
const intakeAddress = () => ((import.meta.env.VITE_SITE_CHANGES_URL as string | undefined) || '/intake').replace(/\/$/, '');

export const siteChangesApi = {
  send: async (siteId: string, changes: readonly StudyEdit[]): Promise<void> => {
    await posted(`/sites/${siteId}/changes`, { changes });
  },

  changeEntrance: async (siteId: string, entrance: EntranceChange): Promise<MarkedEntrance | null> => {
    const response = await posted(`/sites/${siteId}/entrances`, { entrance });
    return ((await response.json()) as { entrance: MarkedEntrance | null }).entrance;
  },

  changeZone: async (siteId: string, zone: ZoneChange): Promise<string | null> => {
    const response = await posted(`/sites/${siteId}/zones`, { zone });
    return ((await response.json()) as { zone: string | null }).zone;
  },

  askForPlaces: async (siteId: string): Promise<void> => {
    await posted(`/sites/${siteId}/layout-request`);
  },
};

async function posted(path: string, body?: object): Promise<Response> {
  const token = await apiClient.ensureToken();
  const response = await fetch(`${intakeAddress()}${path}`, {
    method: 'POST',
    headers: { ...(body && { 'Content-Type': 'application/json' }), Authorization: `Bearer ${token}` },
    body: body && JSON.stringify(body),
  });
  if (!response.ok) throw await refusalFrom(response);
  return response;
}
