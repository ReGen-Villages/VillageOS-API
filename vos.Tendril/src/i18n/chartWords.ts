import { primarySubtag } from './languages';

const en = {
  monthSpan: '{{first}} to {{last}}',
  kept: '{{percent}}% kept',
  above: 'above {{threshold}}',
  below: 'below {{threshold}}',
  yes: 'Yes',
  no: 'No',
  share: 'Share',
  notUsed: 'Not used',
  laidOver: '{{part}}, laid over the others',
  score: 'Score',
  rangeBar: { recordedHigh: 'Recorded high', designHigh: 'Design high', averageHigh: 'Average high', mean: 'Mean', averageLow: 'Average low', designLow: 'Design low', recordedLow: 'Recorded low' },
  boxPlot: { whiskerLow: 'Line bottom', boxLow: 'Box bottom', median: 'Median', boxHigh: 'Box top', whiskerHigh: 'Line top', percentile: 'Percentile {{value}}' },
};

export type ChartWords = typeof en;

/** The words a chart writes beside its figures, held here because the console draws them and `readWidget` reads them out. */
export const CHART_WORDS = {
  en,
  de: {
    monthSpan: '{{first}} bis {{last}}', kept: '{{percent}} % verbleiben', above: 'über {{threshold}}', below: 'unter {{threshold}}', yes: 'Ja', no: 'Nein',
    share: 'Anteil', notUsed: 'Nicht genutzt', laidOver: '{{part}}, liegt über den anderen', score: 'Punktzahl',
    rangeBar: { recordedHigh: 'Höchstwert', designHigh: 'Auslegungshoch', averageHigh: 'Mittleres Hoch', mean: 'Mittel', averageLow: 'Mittleres Tief', designLow: 'Auslegungstief', recordedLow: 'Tiefstwert' },
    boxPlot: { whiskerLow: 'Linie unten', boxLow: 'Box unten', median: 'Median', boxHigh: 'Box oben', whiskerHigh: 'Linie oben', percentile: 'Perzentil {{value}}' },
  },
  es: {
    monthSpan: 'de {{first}} a {{last}}', kept: '{{percent}} % se mantiene', above: 'por encima de {{threshold}}', below: 'por debajo de {{threshold}}', yes: 'Sí', no: 'No',
    share: 'Proporción', notUsed: 'Sin usar', laidOver: '{{part}}, superpuesto a los demás', score: 'Puntuación',
    rangeBar: { recordedHigh: 'Máxima registrada', designHigh: 'Máxima de diseño', averageHigh: 'Máxima media', mean: 'Media', averageLow: 'Mínima media', designLow: 'Mínima de diseño', recordedLow: 'Mínima registrada' },
    boxPlot: { whiskerLow: 'Línea abajo', boxLow: 'Caja abajo', median: 'Mediana', boxHigh: 'Caja arriba', whiskerHigh: 'Línea arriba', percentile: 'Percentil {{value}}' },
  },
  fr: {
    monthSpan: 'de {{first}} à {{last}}', kept: '{{percent}} % conservés', above: 'au-dessus de {{threshold}}', below: 'en dessous de {{threshold}}', yes: 'Oui', no: 'Non',
    share: 'Part', notUsed: 'Non utilisé', laidOver: '{{part}}, superposé aux autres', score: 'Score',
    rangeBar: { recordedHigh: 'Maximum enregistré', designHigh: 'Maximum de conception', averageHigh: 'Maximum moyen', mean: 'Moyenne', averageLow: 'Minimum moyen', designLow: 'Minimum de conception', recordedLow: 'Minimum enregistré' },
    boxPlot: { whiskerLow: 'Bas du trait', boxLow: 'Bas de la boîte', median: 'Médiane', boxHigh: 'Haut de la boîte', whiskerHigh: 'Haut du trait', percentile: 'Centile {{value}}' },
  },
  it: {
    monthSpan: 'da {{first}} a {{last}}', kept: '{{percent}}% mantenuto', above: 'sopra {{threshold}}', below: 'sotto {{threshold}}', yes: 'Sì', no: 'No',
    share: 'Quota', notUsed: 'Non utilizzato', laidOver: '{{part}}, sovrapposto agli altri', score: 'Punteggio',
    rangeBar: { recordedHigh: 'Massima registrata', designHigh: 'Massima di progetto', averageHigh: 'Massima media', mean: 'Media', averageLow: 'Minima media', designLow: 'Minima di progetto', recordedLow: 'Minima registrata' },
    boxPlot: { whiskerLow: 'Linea in basso', boxLow: 'Scatola in basso', median: 'Mediana', boxHigh: 'Scatola in alto', whiskerHigh: 'Linea in alto', percentile: 'Percentile {{value}}' },
  },
  nl: {
    monthSpan: '{{first}} tot en met {{last}}', kept: '{{percent}}% behouden', above: 'boven {{threshold}}', below: 'onder {{threshold}}', yes: 'Ja', no: 'Nee',
    share: 'Aandeel', notUsed: 'Niet gebruikt', laidOver: '{{part}}, ligt over de andere heen', score: 'Score',
    rangeBar: { recordedHigh: 'Hoogste meting', designHigh: 'Ontwerpmaximum', averageHigh: 'Gemiddeld maximum', mean: 'Gemiddelde', averageLow: 'Gemiddeld minimum', designLow: 'Ontwerpminimum', recordedLow: 'Laagste meting' },
    boxPlot: { whiskerLow: 'Lijn onder', boxLow: 'Doos onder', median: 'Mediaan', boxHigh: 'Doos boven', whiskerHigh: 'Lijn boven', percentile: 'Percentiel {{value}}' },
  },
  ar: {
    monthSpan: 'من {{first}} إلى {{last}}', kept: 'يبقى {{percent}}٪', above: 'فوق {{threshold}}', below: 'تحت {{threshold}}', yes: 'نعم', no: 'لا',
    share: 'الحصة', notUsed: 'غير مستخدم', laidOver: '{{part}}، فوق الاستخدامات الأخرى', score: 'النتيجة',
    rangeBar: { recordedHigh: 'أعلى قيمة مسجّلة', designHigh: 'الحد الأعلى التصميمي', averageHigh: 'متوسط الحد الأعلى', mean: 'المتوسط', averageLow: 'متوسط الحد الأدنى', designLow: 'الحد الأدنى التصميمي', recordedLow: 'أدنى قيمة مسجّلة' },
    boxPlot: { whiskerLow: 'أسفل الخط', boxLow: 'أسفل الصندوق', median: 'الوسيط', boxHigh: 'أعلى الصندوق', whiskerHigh: 'أعلى الخط', percentile: 'المئين {{value}}' },
  },
} satisfies Record<string, ChartWords>;

export function chartWordsIn(language: string): ChartWords {
  const byLanguage: Readonly<Record<string, ChartWords | undefined>> = CHART_WORDS;
  return byLanguage[language] ?? byLanguage[primarySubtag(language)] ?? en;
}

export function filledIn(words: string, values: Readonly<Record<string, string | number>>): string {
  return words.replace(/\{\{(\w+)\}\}/g, (place, name: string) => (name in values ? String(values[name]) : place));
}
