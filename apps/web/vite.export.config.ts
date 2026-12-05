import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

// The follower site as exported (decisions/006-export-bundle.md): one classic script and one
// stylesheet, no ES modules and no separate font files, because browsers refuse module scripts and
// cross-file fonts on file:// — and an export has to open straight from a folder or USB stick.
// Output: dist-export/site.js + site.css (scripts/build-sidecar embeds them under wwwroot/export/).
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
    outDir: 'dist-export',
    emptyOutDir: true,
    copyPublicDir: false,
    cssCodeSplit: false,
    chunkSizeWarningLimit: 6000,
    // Fonts and images go inside the stylesheet/script: file:// can't load them as separate files.
    assetsInlineLimit: () => true,
    rollupOptions: {
      input: fileURLToPath(new URL('./src/site/main.ts', import.meta.url)),
      output: {
        format: 'iife',
        entryFileNames: 'site.js',
        assetFileNames: 'site[extname]',
      },
      // MapLibre mentions import.meta for its default worker address; ours is set explicitly.
      onwarn(warning, warn) {
        if (warning.code !== 'EMPTY_IMPORT_META') warn(warning)
      },
    },
  },
})
