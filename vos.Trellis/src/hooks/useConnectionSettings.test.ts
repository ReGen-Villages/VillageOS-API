import { describe, it, expect, vi, beforeEach } from 'vitest';
import { renderHook, waitFor } from '@testing-library/react';

vi.mock('../api/thingApi', () => ({ thingApi: { getEffectiveProperties: vi.fn() } }));
vi.mock('../api/callSettingsApi', () => ({ callSettingsApi: { get: vi.fn() } }));

import { thingApi } from '../api/thingApi';
import { callSettingsApi } from '../api/callSettingsApi';
import { PipelineModel } from '../pipeline/model';
import { connectionSettingsFixture } from '../pipeline/connectionSettings.test.fixture';
import { useConnectionSettings } from './useConnectionSettings';

describe('when the settings of a connection are asked for again', () => {
  const fixture = connectionSettingsFixture({ anotherService: true });

  beforeEach(() => {
    vi.mocked(callSettingsApi.get).mockReset();
    vi.mocked(callSettingsApi.get).mockResolvedValue(fixture.callSettings);
    vi.mocked(thingApi.getEffectiveProperties).mockResolvedValue(fixture.resolved);
  });

  const modelWhereTheServiceStates = (values: Record<string, unknown>) => new PipelineModel(
    fixture.things.map((thing) => thing.Id === fixture.id.service ? { ...thing, Properties: { ...thing.Properties, ...values } } : thing),
    fixture.relationships,
  );

  it('asks again when the service the connection runs on changes, not another Service it has', async () => {
    const { rerender } = renderHook(({ model }) => useConnectionSettings(model, fixture.id.connection), {
      initialProps: { model: modelWhereTheServiceStates({}) },
    });
    await waitFor(() => expect(callSettingsApi.get).toHaveBeenCalledTimes(1));

    rerender({ model: modelWhereTheServiceStates({ callsAgainAtMost: 3 }) });

    await waitFor(() => expect(callSettingsApi.get).toHaveBeenCalledTimes(2));
  });
});
