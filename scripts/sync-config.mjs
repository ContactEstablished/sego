#!/usr/bin/env node
// Copies white-label values from app.config.json into files that can't read it at runtime
// (tauri.conf.json). The API, web UI and Rust shell read app.config.json directly.
import { readFileSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const config = JSON.parse(readFileSync(join(root, 'app.config.json'), 'utf8'))
const tauriPath = join(root, 'apps/desktop/src-tauri/tauri.conf.json')
const tauri = JSON.parse(readFileSync(tauriPath, 'utf8'))

tauri.productName = config.appName
tauri.version = config.version
tauri.identifier = config.bundleId
tauri.bundle.publisher = config.publisher
for (const w of tauri.app.windows) w.title = config.appName

const next = JSON.stringify(tauri, null, 2) + '\n'
if (next !== readFileSync(tauriPath, 'utf8')) {
  writeFileSync(tauriPath, next)
  console.log('sync-config: updated tauri.conf.json')
} else {
  console.log('sync-config: tauri.conf.json already up to date')
}
