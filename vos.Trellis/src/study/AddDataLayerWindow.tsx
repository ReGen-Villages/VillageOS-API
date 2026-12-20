import { useRef, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useTermWords, type TermWording } from '@tendril-ui/tendril';
import { askedUnderTicket, type HeldTicket } from '../api/heldTicket';
import { intakeApi, type FormOptions } from '../api/intakeApi';
import { chosenKinds, fileRemoved, fileSent, kindChosen, layerFileRead, readyToSend, type LayerFile } from './layerFiles';
import type { StudySession } from './SignIn';

const LAYER_FILE_TYPES = '.kml,.kmz,.geojson,.json,.gpx';

async function shapeNamesRead(file: File, emailAddress: string, ticket: HeldTicket): Promise<(string | null)[]> {
  const read = await askedUnderTicket(ticket, (current) => intakeApi.readFile(file, emailAddress, current));
  ticket.current = read.ticket;
  return read.shapeNames;
}

async function layerSent(submissionId: string, layer: LayerFile, ticket: HeldTicket): Promise<string> {
  const sent = await askedUnderTicket(ticket, (current) =>
    intakeApi.sendDocument(submissionId, layer.file, current, chosenKinds(layer)),
  );
  ticket.current = sent.ticket;
  return sent.documentId;
}

async function documentRemoved(submissionId: string, documentId: string, ticket: HeldTicket): Promise<void> {
  ticket.current = await askedUnderTicket(ticket, (current) => intakeApi.removeDocument(submissionId, documentId, current));
}

/** Kept mounted while closed, so the files read so far stay listed when the window is opened again. */
export function AddDataLayerWindow({
  session,
  ticket,
  submissionId,
  layerKinds,
  wording,
  open,
  onClose,
  onLayersChanged,
}: {
  session: StudySession;
  ticket: HeldTicket;
  submissionId: string;
  layerKinds: FormOptions['layerKinds'];
  wording: TermWording;
  open: boolean;
  onClose: () => void;
  onLayersChanged: () => void;
}) {
  const { t } = useTranslation();
  const words = useTermWords(wording);
  const fileInput = useRef<HTMLInputElement | null>(null);
  const [files, setFiles] = useState<readonly LayerFile[]>([]);
  const [busy, setBusy] = useState<string | null>(null);
  const [refusal, setRefusal] = useState<string | null>(null);

  async function read(file: File) {
    setRefusal(null);
    try {
      const shapeNames = await shapeNamesRead(file, session.emailAddress, ticket);
      setFiles((current) => [...current, layerFileRead(crypto.randomUUID(), file, shapeNames)]);
    } catch (error) {
      setRefusal(t('study.location.fileUnreadable', { reason: messageOf(error) }));
    }
  }

  async function send(layer: LayerFile) {
    setBusy(layer.key);
    setRefusal(null);
    try {
      const documentId = await layerSent(submissionId, layer, ticket);
      setFiles((current) => fileSent(current, layer.key, documentId));
      onLayersChanged();
    } catch (error) {
      setRefusal(messageOf(error));
    } finally {
      setBusy(null);
    }
  }

  async function remove(layer: LayerFile) {
    setBusy(layer.key);
    setRefusal(null);
    try {
      if (layer.documentId !== null) {
        await documentRemoved(submissionId, layer.documentId, ticket);
        onLayersChanged();
      }
      setFiles((current) => fileRemoved(current, layer.key));
    } catch (error) {
      setRefusal(messageOf(error));
    } finally {
      setBusy(null);
    }
  }

  return (
    <div
      hidden={!open}
      className={open ? 'fixed inset-0 z-30 flex items-center justify-center p-2 sm:p-4' : undefined}
      role="dialog"
      aria-modal="true"
      aria-label={t('study.layers.title')}
    >
      <div className="absolute inset-0 bg-zinc-900/40 dark:bg-black/60" onClick={onClose} />
      <div className="relative max-h-full w-full max-w-xl overflow-auto rounded-xl border border-zinc-200 bg-white p-4 text-sm shadow-2xl dark:border-zinc-700 dark:bg-zinc-900">
        <header className="flex items-start justify-between gap-4">
          <h2 className="text-lg font-bold">{t('study.layers.title')}</h2>
          <WindowButton onClick={onClose}>{t('study.layers.close')}</WindowButton>
        </header>
        <p className="mt-1 text-zinc-600 dark:text-zinc-300">{t('study.layers.formats')}</p>

        <input
          ref={fileInput}
          type="file"
          accept={LAYER_FILE_TYPES}
          aria-label={t('study.layers.layerFile')}
          className="sr-only"
          onChange={(event) => {
            const file = event.target.files?.[0];
            event.target.value = '';
            if (file !== undefined) void read(file);
          }}
        />
        <p className="mt-3">
          <WindowButton onClick={() => fileInput.current?.click()}>{t('study.layers.chooseFile')}</WindowButton>
        </p>
        {refusal !== null && (
          <p role="alert" className="mt-2 text-red-700 dark:text-red-400">
            {refusal}
          </p>
        )}

        {files.map((layer) => (
          <section key={layer.key} aria-label={layer.file.name} className="mt-4 border-t border-zinc-200 pt-3 dark:border-zinc-700">
            <h3 className="font-semibold">{layer.file.name}</h3>
            {layer.features.length === 0 && <p className="mt-1 text-zinc-600 dark:text-zinc-300">{t('study.layers.noFeatures')}</p>}
            {layer.unnamedShapes && <p className="mt-1 text-zinc-600 dark:text-zinc-300">{t('study.layers.unnamedLeftOut')}</p>}
            <ul className="mt-2 space-y-1">
              {layer.features.map((feature) => (
                <li key={feature.name} className="flex items-center justify-between gap-3">
                  <span className="min-w-0 truncate">{feature.name}</span>
                  <select
                    aria-label={t('study.layers.kindOf', { feature: feature.name })}
                    value={feature.kind ?? ''}
                    disabled={layer.documentId !== null}
                    onChange={(event) => setFiles((current) => kindChosen(current, layer.key, feature.name, event.target.value))}
                    className="rounded-md border border-zinc-300 px-2 py-1 dark:border-zinc-700 dark:bg-zinc-800"
                  >
                    <option value="" disabled>
                      {t('study.layers.noKindChosen')}
                    </option>
                    {layerKinds.map((kind) => (
                      <option key={kind.id} value={kind.id}>
                        {words(kind.name)}
                      </option>
                    ))}
                  </select>
                </li>
              ))}
            </ul>
            <div className="mt-2 flex flex-wrap items-center gap-2">
              {layer.documentId === null ? (
                <WindowButton disabled={!readyToSend(layer) || busy !== null} onClick={() => void send(layer)}>
                  {t('study.layers.send')}
                </WindowButton>
              ) : (
                <span role="status" className="text-zinc-600 dark:text-zinc-300">
                  {t('study.layers.sent')}
                </span>
              )}
              <WindowButton disabled={busy !== null} onClick={() => void remove(layer)}>
                {t('study.layers.remove')}
              </WindowButton>
            </div>
          </section>
        ))}
      </div>
    </div>
  );
}

function WindowButton({ children, onClick, disabled = false }: { children: ReactNode; onClick: () => void; disabled?: boolean }) {
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={disabled}
      className="rounded-md border border-zinc-300 px-3 py-1 disabled:opacity-40 dark:border-zinc-700"
    >
      {children}
    </button>
  );
}

function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}
