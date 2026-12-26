import { createContext } from 'react';

/** True where a page is drawn in a chat application, which can ask the platform nothing: it was handed the page's answers and no more. */
export const DrawnOutsideTheConsole = createContext(false);
