import { copyFile } from 'node:fs/promises'
import { resolve } from 'node:path'

const target = process.argv[2]
if (target !== 'chromium' && target !== 'firefox') {
  throw new Error('Expected extension target "chromium" or "firefox".')
}

await copyFile(
  resolve('manifests', `${target}.json`),
  resolve('dist', target, 'manifest.json'),
)
