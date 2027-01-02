import i18next from 'i18next';
import { DESIGN_FINDING_WORDS } from './designFindingWords';
import { BASE_LANGUAGE } from './languages';

export const TENDRIL_NAMESPACE = 'tendril';

const en = {
  stateCountMissing: 'The number of things in “{{state}}” could not be read.',
  showDecided: 'Show decided',
  cancel: 'Cancel',
  cannotRelate: 'This page cannot relate a row along “{{predicate}}”.',
  rosterUnreadable: 'The list to choose from could not be read.',
  cannotPress: 'This page cannot send changes.',
  choiceNamesNothing: 'This page holds no Thing “{{thing}}”, which this choice names.',
  chooseEachLine: 'The project and the submission differ here. Choose one for each line, then send it again.',
  sideProject: 'Project',
  sideSubmission: 'Submission',
  noValue: 'none',
  keptInTheProject: 'The project’s own values were kept:',
  cannotReadChanges: 'This page cannot read what changed.',
  changesUnreadable: 'What changed could not be read.',
  changedSincePromotion: 'Changed since the promotion of {{at}}:',
  changedSinceDecision: 'Changed since the decision of {{at}}:',
  sameAsPromotion: 'No input differs from the promotion of {{at}}.',
  sameAsDecision: 'No input differs from the decision of {{at}}.',
  changedFromTo: '{{subject}}: {{earlier}} → {{now}}',
  earlierNotKnown: 'earlier figure not known',
  nothingFilledIn: 'Nothing was filled in, so nothing was changed.',
  designFinding: DESIGN_FINDING_WORDS.en,
};

export type TendrilWords = typeof en;

/** Arabic is held once, as `ar`, because i18next falls back to it from `ar-SA` and `ar-AE`. */
export const TENDRIL_WORDS: Readonly<Record<string, TendrilWords>> = {
  en,
  de: { stateCountMissing: 'Die Anzahl der Dinge in „{{state}}“ konnte nicht gelesen werden.', showDecided: 'Entschiedene zeigen', cancel: 'Abbrechen', cannotRelate: 'Diese Seite kann eine Zeile nicht über „{{predicate}}“ verknüpfen.', rosterUnreadable: 'Die Liste zur Auswahl konnte nicht gelesen werden.', cannotPress: 'Diese Seite kann keine Änderungen senden.', choiceNamesNothing: 'Diese Seite enthält kein Ding „{{thing}}“, das diese Auswahl nennt.', chooseEachLine: 'Projekt und Einreichung unterscheiden sich hier. Wählen Sie für jede Zeile eine Seite und senden Sie dann erneut.', sideProject: 'Projekt', sideSubmission: 'Einreichung', noValue: 'kein Wert', keptInTheProject: 'Die eigenen Werte des Projekts wurden beibehalten:', cannotReadChanges: 'Diese Seite kann nicht lesen, was sich geändert hat.', changesUnreadable: 'Was sich geändert hat, konnte nicht gelesen werden.', changedSincePromotion: 'Geändert seit der Übernahme vom {{at}}:', changedSinceDecision: 'Geändert seit der Entscheidung vom {{at}}:', sameAsPromotion: 'Keine Eingabe weicht von der Übernahme vom {{at}} ab.', sameAsDecision: 'Keine Eingabe weicht von der Entscheidung vom {{at}} ab.', changedFromTo: '{{subject}}: {{earlier}} → {{now}}', earlierNotKnown: 'früherer Wert nicht bekannt', nothingFilledIn: 'Es wurde nichts ausgefüllt, daher wurde nichts geändert.', designFinding: DESIGN_FINDING_WORDS.de},
  es: { stateCountMissing: 'No se ha podido leer el número de cosas en «{{state}}».', showDecided: 'Mostrar decididos', cancel: 'Cancelar', cannotRelate: 'Esta página no puede relacionar una fila mediante «{{predicate}}».', rosterUnreadable: 'No se ha podido leer la lista para elegir.', cannotPress: 'Esta página no puede enviar cambios.', choiceNamesNothing: 'Esta página no contiene ninguna cosa «{{thing}}», que esta opción nombra.', chooseEachLine: 'El proyecto y el envío difieren aquí. Elija uno para cada línea y vuelva a enviar.', sideProject: 'Proyecto', sideSubmission: 'Envío', noValue: 'ninguno', keptInTheProject: 'Se conservaron los valores propios del proyecto:', cannotReadChanges: 'Esta página no puede leer lo que ha cambiado.', changesUnreadable: 'No se ha podido leer lo que ha cambiado.', changedSincePromotion: 'Cambios desde la promoción del {{at}}:', changedSinceDecision: 'Cambios desde la decisión del {{at}}:', sameAsPromotion: 'Ningún dato difiere de la promoción del {{at}}.', sameAsDecision: 'Ningún dato difiere de la decisión del {{at}}.', changedFromTo: '{{subject}}: {{earlier}} → {{now}}', earlierNotKnown: 'valor anterior desconocido', nothingFilledIn: 'No se ha rellenado nada, así que no se ha cambiado nada.', designFinding: DESIGN_FINDING_WORDS.es},
  fr: { stateCountMissing: 'Le nombre de choses dans « {{state}} » n’a pas pu être lu.', showDecided: 'Afficher les décidés', cancel: 'Annuler', cannotRelate: 'Cette page ne peut pas relier une ligne par « {{predicate}} ».', rosterUnreadable: 'La liste où choisir n’a pas pu être lue.', cannotPress: 'Cette page ne peut pas envoyer de modifications.', choiceNamesNothing: 'Cette page ne contient aucune chose « {{thing}} », que ce choix nomme.', chooseEachLine: 'Le projet et la soumission diffèrent ici. Choisissez l’un des deux pour chaque ligne, puis envoyez à nouveau.', sideProject: 'Projet', sideSubmission: 'Soumission', noValue: 'aucune valeur', keptInTheProject: 'Les valeurs propres au projet ont été conservées :', cannotReadChanges: 'Cette page ne peut pas lire ce qui a changé.', changesUnreadable: 'Ce qui a changé n’a pas pu être lu.', changedSincePromotion: 'Modifié depuis la promotion du {{at}} :', changedSinceDecision: 'Modifié depuis la décision du {{at}} :', sameAsPromotion: 'Aucune donnée ne diffère de la promotion du {{at}}.', sameAsDecision: 'Aucune donnée ne diffère de la décision du {{at}}.', changedFromTo: '{{subject}} : {{earlier}} → {{now}}', earlierNotKnown: 'valeur antérieure inconnue', nothingFilledIn: 'Rien n’a été rempli, donc rien n’a été modifié.', designFinding: DESIGN_FINDING_WORDS.fr},
  it: { stateCountMissing: 'Impossibile leggere il numero di cose in «{{state}}».', showDecided: 'Mostra decisi', cancel: 'Annulla', cannotRelate: 'Questa pagina non può collegare una riga tramite «{{predicate}}».', rosterUnreadable: 'Impossibile leggere l’elenco da cui scegliere.', cannotPress: 'Questa pagina non può inviare modifiche.', choiceNamesNothing: 'Questa pagina non contiene alcuna cosa «{{thing}}», che questa scelta nomina.', chooseEachLine: 'Il progetto e la proposta inviata differiscono qui. Scegliere uno dei due per ogni riga, poi inviare di nuovo.', sideProject: 'Progetto', sideSubmission: 'Proposta inviata', noValue: 'nessun valore', keptInTheProject: 'I valori propri del progetto sono stati mantenuti:', cannotReadChanges: 'Questa pagina non può leggere che cosa è cambiato.', changesUnreadable: 'Impossibile leggere che cosa è cambiato.', changedSincePromotion: 'Modifiche dopo la promozione del {{at}}:', changedSinceDecision: 'Modifiche dopo la decisione del {{at}}:', sameAsPromotion: 'Nessun dato differisce dalla promozione del {{at}}.', sameAsDecision: 'Nessun dato differisce dalla decisione del {{at}}.', changedFromTo: '{{subject}}: {{earlier}} → {{now}}', earlierNotKnown: 'valore precedente non noto', nothingFilledIn: 'Non è stato compilato nulla, quindi nulla è stato modificato.', designFinding: DESIGN_FINDING_WORDS.it},
  nl: { stateCountMissing: 'Het aantal dingen in ‘{{state}}’ kon niet worden gelezen.', showDecided: 'Besliste tonen', cancel: 'Annuleren', cannotRelate: 'Deze pagina kan een rij niet verbinden via ‘{{predicate}}’.', rosterUnreadable: 'De lijst om uit te kiezen kon niet worden gelezen.', cannotPress: 'Deze pagina kan geen wijzigingen verzenden.', choiceNamesNothing: 'Deze pagina bevat geen ding ‘{{thing}}’, dat deze keuze noemt.', chooseEachLine: 'Het project en de inzending verschillen hier. Kies er één voor elke regel en verzend opnieuw.', sideProject: 'Project', sideSubmission: 'Inzending', noValue: 'geen waarde', keptInTheProject: 'De eigen waarden van het project zijn behouden:', cannotReadChanges: 'Deze pagina kan niet lezen wat er is gewijzigd.', changesUnreadable: 'Wat er is gewijzigd, kon niet worden gelezen.', changedSincePromotion: 'Gewijzigd sinds de bevordering van {{at}}:', changedSinceDecision: 'Gewijzigd sinds de beslissing van {{at}}:', sameAsPromotion: 'Geen enkel gegeven verschilt van de bevordering van {{at}}.', sameAsDecision: 'Geen enkel gegeven verschilt van de beslissing van {{at}}.', changedFromTo: '{{subject}}: {{earlier}} → {{now}}', earlierNotKnown: 'eerdere waarde niet bekend', nothingFilledIn: 'Er is niets ingevuld, dus is er niets gewijzigd.', designFinding: DESIGN_FINDING_WORDS.nl},
  ar: { stateCountMissing: 'تعذّرت قراءة عدد الأشياء في «{{state}}».', showDecided: 'إظهار ما تقرّر', cancel: 'إلغاء', cannotRelate: 'لا تستطيع هذه الصفحة ربط صف عبر «{{predicate}}».', rosterUnreadable: 'تعذّرت قراءة القائمة للاختيار منها.', cannotPress: 'لا تستطيع هذه الصفحة إرسال تغييرات.', choiceNamesNothing: 'لا تحتوي هذه الصفحة على الشيء «{{thing}}» الذي يسمّيه هذا الخيار.', chooseEachLine: 'يختلف المشروع والطلب المقدَّم هنا. اختر أحدهما لكل سطر، ثم أرسل من جديد.', sideProject: 'المشروع', sideSubmission: 'الطلب المقدَّم', noValue: 'لا قيمة', keptInTheProject: 'أُبقيت قيم المشروع كما هي:', cannotReadChanges: 'لا تستطيع هذه الصفحة قراءة ما تغيّر.', changesUnreadable: 'تعذّرت قراءة ما تغيّر.', changedSincePromotion: 'ما تغيّر منذ الترقية بتاريخ {{at}}:', changedSinceDecision: 'ما تغيّر منذ القرار بتاريخ {{at}}:', sameAsPromotion: 'لا يختلف أي مُدخل عن الترقية بتاريخ {{at}}.', sameAsDecision: 'لا يختلف أي مُدخل عن القرار بتاريخ {{at}}.', changedFromTo: '{{subject}}: {{earlier}} ← {{now}}', earlierNotKnown: 'القيمة السابقة غير معروفة', nothingFilledIn: 'لم يُملأ أي حقل، لذلك لم يتغيّر شيء.', designFinding: DESIGN_FINDING_WORDS.ar},
};

/** Set on every sentence because a host's own i18next may escape values for a web page or name no fallback language. */
export const TENDRIL_SENTENCE_OPTIONS = { fallbackLng: BASE_LANGUAGE, interpolation: { escapeValue: false } };

export function tendrilWord(key: Exclude<keyof TendrilWords, 'designFinding'>, values?: Record<string, unknown>): string {
  return i18next.t(key, { ...values, ns: TENDRIL_NAMESPACE, ...TENDRIL_SENTENCE_OPTIONS });
}
