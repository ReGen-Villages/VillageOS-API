export const PIPELINES_ROUTE = '/pipelines/:pipelineId?';

export const PIPELINE_TRACE_ROUTE = '/pipelines/trace/:tracedThingId';

export const pipelineAddress = (pipelineId?: string) =>
  pipelineId ? `/pipelines/${encodeURIComponent(pipelineId)}` : '/pipelines';

export const traceAddress = (thingId: string) => `/pipelines/trace/${encodeURIComponent(thingId)}`;
