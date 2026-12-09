import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { connectionsApi, type Connection } from '../api/connectionsApi';
import { formatDateTime } from '../utils/formatters';

export function ConnectionsPage() {
  const { t } = useTranslation();
  const [connections, setConnections] = useState<Connection[] | null>(null);
  const [refusal, setRefusal] = useState<string | null>(null);

  useEffect(() => {
    let current = true;
    connectionsApi.list().then(
      (listed) => {
        if (current) setConnections(listed.filter((connection) => !connection.ended));
      },
      (error: Error) => {
        if (current) setRefusal(error.message);
      },
    );
    return () => {
      current = false;
    };
  }, []);

  const end = async (id: string) => {
    setRefusal(null);
    try {
      await connectionsApi.end(id);
      setConnections((held) => held?.filter((connection) => connection.id !== id) ?? null);
    } catch (error) {
      setRefusal((error as Error).message);
    }
  };

  return (
    <div className="h-full overflow-auto p-6">
      <h1 className="mb-4 text-2xl font-bold text-zinc-900 dark:text-white">{t('chatApplications.connectionsTitle')}</h1>
      {refusal && (
        <p role="alert" className="mb-4 text-sm text-red-700 break-words dark:text-red-400">
          {refusal}
        </p>
      )}
      {connections?.length === 0 && (
        <p className="text-sm text-zinc-500 dark:text-zinc-400">{t('chatApplications.noConnections')}</p>
      )}
      {connections && connections.length > 0 && (
        <table className="w-full text-sm">
          <thead>
            <tr className="border-b border-zinc-200 text-zinc-500 dark:border-zinc-700">
              <th className="py-2 text-start font-medium">{t('chatApplications.application')}</th>
              <th className="py-2 text-start font-medium">{t('chatApplications.allowed')}</th>
              <th className="py-2 text-start font-medium">{t('chatApplications.allowedOn')}</th>
              <th className="py-2 text-start font-medium">{t('chatApplications.lastUsed')}</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {connections.map((connection) => (
              <tr key={connection.id} className="border-b border-zinc-100 dark:border-zinc-800">
                <td className="py-2">{connection.clientName ?? connection.client}</td>
                <td className="py-2">
                  {connection.allowed === 'write' ? t('chatApplications.readAndChange') : t('chatApplications.readOnly')}
                </td>
                <td className="py-2">{formatDateTime(connection.allowedUtc)}</td>
                <td className="py-2">{formatDateTime(connection.lastUsedUtc)}</td>
                <td className="py-2 text-end">
                  <button
                    type="button"
                    onClick={() => void end(connection.id)}
                    className="rounded border border-zinc-300 px-2 py-1 hover:bg-red-100 hover:text-red-600 dark:border-zinc-600 dark:hover:bg-red-900/30 dark:hover:text-red-400"
                  >
                    {t('chatApplications.end')}
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  );
}
