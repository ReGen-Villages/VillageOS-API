/** The messages of the MCP Apps extension, 2026-01-26: JSON-RPC between this view and the application that opened it. */

interface Message {
  jsonrpc: '2.0';
  id?: number | string;
  method?: string;
  params?: Record<string, unknown>;
  result?: Record<string, unknown>;
}

export interface ChatApplication {
  tellSize: (width: number, height: number) => void;
  disconnect: () => void;
}

const PROTOCOL_VERSION = '2026-01-26';
const CONNECTING = 1;

const send = (message: Omit<Message, 'jsonrpc'>) => window.parent.postMessage({ jsonrpc: '2.0', ...message }, '*');

function followTheme(context: unknown) {
  const theme = (context as { theme?: unknown } | undefined)?.theme;
  if (theme === 'dark' || theme === 'light') document.documentElement.classList.toggle('dark', theme === 'dark');
}

export function connectToTheChat(onResult: (structuredContent: unknown) => void): ChatApplication {
  const hear = (event: MessageEvent) => {
    if (event.source !== window.parent) return;
    const message = event.data as Message | null;
    if (message?.jsonrpc !== '2.0') return;

    if (message.method === undefined) {
      if (message.id !== CONNECTING || !message.result) return;
      followTheme(message.result.hostContext);
      send({ method: 'ui/notifications/initialized', params: {} });
    } else if (message.method === 'ui/notifications/tool-result') {
      onResult(message.params?.structuredContent);
    } else if (message.method === 'ui/notifications/host-context-changed') {
      followTheme(message.params);
    } else if (message.id !== undefined) {
      send({ id: message.id, result: {} });
    }
  };

  window.addEventListener('message', hear);
  send({
    id: CONNECTING,
    method: 'ui/initialize',
    params: { protocolVersion: PROTOCOL_VERSION, appInfo: { name: 'hypha-page', version: '1.0.0' }, appCapabilities: {} },
  });
  return {
    tellSize: (width, height) => send({ method: 'ui/notifications/size-changed', params: { width, height } }),
    disconnect: () => window.removeEventListener('message', hear),
  };
}
