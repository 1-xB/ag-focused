import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv } from 'vite'

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '')

  return {
    plugins: [react()],
    server: {
      proxy: {
        '/api': {
          target: env.AG_FOCUSED_API_URL || 'http://localhost:5163',
          changeOrigin: true,
        },
      },
    },
  }
})
