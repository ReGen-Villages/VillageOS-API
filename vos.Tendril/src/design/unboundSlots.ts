import type { Widget } from '../types/dashboard';

export function unboundSlots(widget: Widget): string[] {
  switch (widget.type) {
    case 'kpi':
    case 'heatmap':
      return widget.value ? [] : ['value'];
    case 'table':
    case 'listDetail':
    case 'gantt':
    case 'action':
    case 'depthProfile':
    case 'pie':
    case 'shareBoxes':
    case 'checkList':
      return widget.rows ? [] : ['rows'];
    case 'criteriaList': return [widget.rows ? null : 'rows', widget.judged ? null : 'judged'].filter((slot): slot is string => slot !== null);
    case 'leaderboard': return widget.entities ? [] : ['entities'];
    case 'densityGrid': return widget.cells ? [] : ['cells'];
    case 'gridMap': return widget.grid ? [] : ['grid'];
    case 'placesMap': return widget.outline ? [] : ['outline'];
    case 'profileLine': return widget.profile ? [] : ['profile'];
    case 'raisedSurface': return widget.surface ? [] : ['surface'];
    case 'columns':
    case 'historyTable':
      return widget.series?.length && widget.series.every((entry) => entry.value) ? [] : ['series'];
    case 'monthStrip': return widget.value ? [] : ['value'];
    case 'polarShares': return [widget.counts || widget.shareKey ? null : 'counts', widget.cells ? null : 'cells'].filter((slot): slot is string => slot !== null);
    case 'rangeBar':
    case 'boxPlot':
      return widget.months ? [] : ['months'];
    case 'divergingBar': return [widget.up ? null : 'up', widget.down ? null : 'down'].filter((slot): slot is string => slot !== null);
    case 'smallMultiples': return [widget.bars ? null : 'bars', widget.line ? null : 'line'].filter((slot): slot is string => slot !== null);
    default: return [];
  }
}
