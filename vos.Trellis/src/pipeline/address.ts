export const PIPELINES_ROUTE = '/pipelines/:pipelineId?';

export const pipelineAddress = (pipelineId?: string) =>
  pipelineId ? `/pipelines/${encodeURIComponent(pipelineId)}` : '/pipelines';
