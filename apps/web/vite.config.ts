/// <reference types="vitest/config" />
import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

// Two entry points: studio.html (authoring app, served by the API) and index.html (follower site,
// also used for exports). base './' keeps asset URLs relative so an export opens from file://.
export default defineConfig({
  base: './',
  plugins: [vue()],
  resolve: {
    alias: {
      '@shared': fileURLToPath(new URL('./src/shared', import.meta.url)),
      '@templates': fileURLToPath(new URL('../../templates', import.meta.url)),
      '@app-config': fileURLToPath(new URL('../../app.config.json', import.meta.url)),
    },
  },
  build: {
    // MapLibre is about 1 MB and only loads with the map pages.
    chunkSizeWarningLimit: 1600,
    rollupOptions: {
      input: {
        studio: fileURLToPath(new URL('./studio.html', import.meta.url)),
        site: fileURLToPath(new URL('./index.html', import.meta.url)),
      },
    },
  },
  server: {
    port: 5420,
    strictPort: true,
    fs: { allow: ['..', '../../templates', '../../app.config.json'] },
    proxy: {
      // scripts/dev runs the API with --dev on this port.
      '/api': { target: 'http://127.0.0.1:5421', changeOrigin: false },
    },
  },
  test: {
    environment: 'happy-dom',
    include: ['src/**/*.test.ts'],
  },
})
