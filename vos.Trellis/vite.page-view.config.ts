import { defineConfig, type Plugin } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { resolve } from 'node:path'
import { TENDRIL_SHARES } from './build/tendrilShares'

const DRAWS_NOTHING = '\0draws-nothing'

// Neither is ever mounted in the view, and each would put a drawing library of its own into the one file.
const MAP_AND_3D_SCENE = /\/(MapView|RaisedSurfaceScene)$/

const withoutTheMapAndThe3DScene: Plugin = {
  name: 'without-the-map-and-the-3d-scene',
  enforce: 'pre',
  resolveId: (id) => (MAP_AND_3D_SCENE.test(id) ? DRAWS_NOTHING : null),
  load: (id) => (id === DRAWS_NOTHING ? 'export const MapView = () => null; export default MapView;' : null),
}

// vos.Pages/bundle/buildPageView.mjs runs this and writes the page it makes into one file.
export default defineConfig({
  plugins: [withoutTheMapAndThe3DScene, react(), tailwindcss()],
  resolve: { dedupe: TENDRIL_SHARES },
  publicDir: false,
  build: {
    write: false,
    modulePreload: false,
    cssCodeSplit: false,
    assetsInlineLimit: Number.MAX_SAFE_INTEGER,
    chunkSizeWarningLimit: Number.MAX_SAFE_INTEGER,
    rollupOptions: {
      input: resolve(__dirname, 'page-view.html'),
      output: { inlineDynamicImports: true },
    },
  },
})
