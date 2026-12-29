import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { connectToTheChat } from './chatApplication';
import type { HandedPage } from './handedPage';
import { PageInTheChat } from './PageInTheChat';

export function PageFromTheChat() {
  const { t } = useTranslation();
  const [answered, setAnswered] = useState<{ page: HandedPage | undefined } | null>(null);
  const drawn = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const application = connectToTheChat((page) => setAnswered({ page: page as HandedPage | undefined }));
    const box = drawn.current!;
    const tellSize = () => {
      const { width, height } = box.getBoundingClientRect();
      application.tellSize(Math.ceil(width), Math.ceil(height));
    };
    const observer = new ResizeObserver(tellSize);
    observer.observe(box);
    tellSize();
    return () => {
      observer.disconnect();
      application.disconnect();
    };
  }, []);

  return (
    <div ref={drawn} className="bg-zinc-50 text-zinc-900 dark:bg-zinc-950 dark:text-zinc-100">
      {answered && (answered.page ? <PageInTheChat handed={answered.page} /> : <p className="p-4 text-sm">{t('pageView.notDrawn')}</p>)}
    </div>
  );
}
