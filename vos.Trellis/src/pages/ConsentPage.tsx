import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import {
  consentApi,
  sendBrowserTo,
  type AllowedChoice,
  type ConsentChoice,
  type WaitingRequest,
} from '../api/consentApi';

/** Reached from the broker's `/oauth/authorize`; `?request=` names the application's waiting request. */
export function ConsentPage() {
  const [parameters] = useSearchParams();
  const request = parameters.get('request') ?? '';
  const { t } = useTranslation();
  const [waiting, setWaiting] = useState<WaitingRequest | null>(null);
  const [chosen, setChosen] = useState<AllowedChoice>('read');
  const [refusal, setRefusal] = useState<string | null>(null);
  const [sending, setSending] = useState(false);

  useEffect(() => {
    let current = true;
    consentApi.read(request).then(
      (read) => {
        if (!current) return;
        setWaiting(read);
        setChosen(read.mayAllow.includes(read.asked) ? read.asked : 'read');
      },
      (error: Error) => {
        if (current) setRefusal(error.message);
      },
    );
    return () => {
      current = false;
    };
  }, [request]);

  const send = async (choice: ConsentChoice) => {
    setSending(true);
    try {
      sendBrowserTo((await consentApi.answer(request, choice)).returnTo);
    } catch (error) {
      setRefusal((error as Error).message);
      setSending(false);
    }
  };

  const choiceInWords = (choice: AllowedChoice) =>
    choice === 'write' ? t('chatApplications.readAndChange') : t('chatApplications.readOnly');

  return (
    <div className="h-full overflow-auto p-6">
      <div className="mx-auto max-w-md rounded-lg border border-zinc-200 p-6 dark:border-zinc-700">
        <h1 className="mb-4 text-xl font-bold text-zinc-900 dark:text-white">{t('chatApplications.consentTitle')}</h1>
        {refusal && (
          <p role="alert" className="mb-4 text-sm text-red-700 break-words dark:text-red-400">
            {refusal}
          </p>
        )}
        {!waiting && !refusal && (
          <p className="text-sm text-zinc-500 dark:text-zinc-400">{t('chatApplications.reading')}</p>
        )}
        {waiting && (
          <>
            <p className="mb-4 text-sm text-zinc-700 dark:text-zinc-300">
              {t('chatApplications.asks', { client: waiting.clientName })}
            </p>
            {waiting.pageHost && (
              <p data-testid="page-host" className="mb-4 text-sm text-zinc-700 break-words dark:text-zinc-300">
                {t('chatApplications.pageHost', { host: waiting.pageHost })}
              </p>
            )}
            <fieldset className="mb-6 flex flex-col gap-2">
              <legend className="mb-2 text-sm font-medium">{t('chatApplications.allowWhat')}</legend>
              {waiting.mayAllow.map((choice) => (
                <label key={choice} className="flex items-center gap-2 text-sm">
                  <input
                    type="radio"
                    name="choice"
                    value={choice}
                    checked={chosen === choice}
                    onChange={() => setChosen(choice)}
                  />
                  {choiceInWords(choice)}
                </label>
              ))}
            </fieldset>
            <div className="flex justify-end gap-2">
              <button
                type="button"
                disabled={sending}
                onClick={() => void send('refuse')}
                className="rounded border border-zinc-300 px-3 py-1.5 text-sm hover:bg-zinc-100 disabled:opacity-50 dark:border-zinc-600 dark:hover:bg-zinc-800"
              >
                {t('chatApplications.refuse')}
              </button>
              <button
                type="button"
                disabled={sending}
                onClick={() => void send(chosen)}
                className="rounded bg-emerald-600 px-3 py-1.5 text-sm text-white hover:bg-emerald-700 disabled:opacity-50"
              >
                {t('chatApplications.allow')}
              </button>
            </div>
          </>
        )}
      </div>
    </div>
  );
}
