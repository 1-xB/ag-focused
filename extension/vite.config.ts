import { resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { defineConfig } from 'vite'

const extensionRoot = fileURLToPath(new URL('.', import.meta.url))

export default defineConfig(({ mode }) => {
  if (mode !== 'chromium' && mode !== 'firefox') {
    throw new Error(`Unsupported extension build target: ${mode}`)
  }

  return {
    build: {
      outDir: `dist/${mode}`,
      emptyOutDir: true,
      rollupOptions: {
        preserveEntrySignatures: 'strict',
        input: {
          background: resolve(extensionRoot, 'src/background.ts'),
          options: resolve(extensionRoot, 'options.html'),
        },
        output: {
          entryFileNames: '[name].js',
          format: 'es',
        },
      },
    },
  }
})
