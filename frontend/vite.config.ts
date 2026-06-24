import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import { fileURLToPath, URL } from 'node:url'

export default defineConfig({
  plugins: [vue(), tailwindcss()],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    host: '0.0.0.0',
    proxy: {
      '/api': {
        target: 'http://127.0.0.1:5118',
        changeOrigin: true,
      },
      '/auth': {
        target: 'http://127.0.0.1:5118',
        changeOrigin: true,
      },
      '/hubs': {
        target: 'http://127.0.0.1:5118',
        changeOrigin: true,
        ws: true,
      },
      // ai-orchestrator (dockerized FastAPI on :8010). In prod the frontend's nginx strips the
      // /orchestrator prefix; in dev vite must do the same so the Copilot chat reaches the service.
      '/orchestrator': {
        target: 'http://127.0.0.1:8010',
        changeOrigin: true,
        rewrite: (path) => path.replace(/^\/orchestrator/, ''),
      },
      '/proactive': {
        target: 'http://127.0.0.1:8010',
        changeOrigin: true,
      },
    },
  },
})
