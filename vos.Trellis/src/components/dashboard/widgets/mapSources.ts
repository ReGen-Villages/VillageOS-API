import { createContext } from 'react';
import type { BasemapSource } from '../../../types/basemap';

/** The basemap sources the page's model declares; an overlay map with none draws on a plain ground. */
export const MapSources = createContext<readonly BasemapSource[]>([]);
