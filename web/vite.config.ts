import tailwindcss from '@tailwindcss/vite'
import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vitest/config'

// ASP.NET serves the built SPA in production, so Vite builds straight into the
// API's wwwroot with fixed filenames (no manifest needed by the Razor shell).
const apiTarget = 'http://localhost:5080'

// https://vite.dev/config/
export default defineConfig({
  plugins: [vue(), tailwindcss()],
  server: {
    port: 5173,
    proxy: {
      '/api': { target: apiTarget, changeOrigin: true },
    },
  },
  build: {
    outDir: '../src/Riva.Api/wwwroot',
    // The directory holds a tracked .gitkeep, so `npm run prebuild` clears the
    // generated files instead of letting Vite empty the whole directory.
    emptyOutDir: false,
    rollupOptions: {
      output: {
        entryFileNames: 'assets/[name].js',
        chunkFileNames: 'assets/[name].js',
        assetFileNames: 'assets/[name][extname]',
      },
    },
  },
  test: {
    environment: 'jsdom',
    include: ['src/**/*.test.ts'],
    // The colour-scheme test asserts on the stylesheet Tailwind compiles, so CSS imports have to be
    // processed instead of stubbed out.
    css: true,
  },
})
