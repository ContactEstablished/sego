#!/usr/bin/env node
// Runs the app for development. Called by scripts/dev.ps1 and scripts/dev.sh.
//
//   node scripts/dev.mjs            browser mode: API (--dev, port 5421) + Vite (5420), opens the studio
//   node scripts/dev.mjs tauri      same, inside the Tauri window (hot reload)
//   node scripts/dev.mjs sidecar    the real thing: builds the sidecar and runs `tauri dev`, which
//                                   launches it, waits for READY and loads the embedded UI
//
// Dev app-data (settings, logs) goes to .local/dev-appdata so it never touches a real install.
import { spawn, execFileSync } from 'node:child_process'
import { mkdirSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const mode = process.argv[2] ?? 'browser'
const API_PORT = 5421
const WEB_PORT = 5420
const appData = join(root, '.local', 'dev-appdata')
const isWin = process.platform === 'win32'
const children = []

function start(name, cmd, args, opts = {}) {
  const child = spawn(cmd, args, { cwd: root, stdio: 'inherit', shell: isWin, ...opts })
  child.on('exit', (code) => {
    console.log(`[dev] ${name} exited (${code ?? 'signal'})`)
    shutdown(code ?? 0)
  })
  children.push(child)
  return child
}

let stopping = false
function shutdown(code) {
  if (stopping) return
  stopping = true
  for (const c of children) {
    if (c.exitCode === null) {
      if (isWin) {
        try { execFileSync('taskkill', ['/pid', String(c.pid), '/T', '/F'], { stdio: 'ignore' }) } catch { /* already gone */ }
      } else {
        c.kill('SIGTERM')
      }
    }
  }
  process.exit(code)
}
process.on('SIGINT', () => shutdown(0))
process.on('SIGTERM', () => shutdown(0))

async function waitFor(url, label, timeoutMs = 180_000) {
  const until = Date.now() + timeoutMs
  while (Date.now() < until) {
    try { if ((await fetch(url)).ok) return } catch { /* not up yet */ }
    await new Promise((r) => setTimeout(r, 500))
  }
  throw new Error(`${label} didn't start within ${timeoutMs / 1000}s`)
}

function openBrowser(url) {
  const [cmd, args] = isWin ? ['cmd', ['/c', 'start', '', url]] : process.platform === 'darwin' ? ['open', [url]] : ['xdg-open', [url]]
  spawn(cmd, args, { stdio: 'ignore', detached: true }).unref()
}

execFileSync('node', [join(root, 'scripts/sync-config.mjs')], { stdio: 'inherit' })
mkdirSync(appData, { recursive: true })

if (mode === 'sidecar') {
  execFileSync('node', [join(root, 'scripts/build-sidecar.mjs')], { stdio: 'inherit' })
  start('tauri', 'npm', ['run', 'tauri', '--workspace', 'apps/desktop', '--', 'dev'])
} else if (mode === 'browser' || mode === 'tauri') {
  start('api', 'dotnet', ['watch', '--project', 'apps/api/Journey.Api', '--no-hot-reload', '--', '--dev', '--port', String(API_PORT), '--app-data', appData], {
    env: { ...process.env, DOTNET_WATCH_SUPPRESS_LAUNCH_BROWSER: '1' },
  })
  start('vite', 'npm', ['run', 'dev', '--workspace', 'apps/web', '--', '--port', String(WEB_PORT), '--strictPort'])
  await waitFor(`http://127.0.0.1:${API_PORT}/api/system/health`, 'The API')
  await waitFor(`http://localhost:${WEB_PORT}/studio.html`, 'Vite')
  const studio = `http://localhost:${WEB_PORT}/studio.html`
  if (mode === 'browser') {
    console.log(`\n[dev] Studio: ${studio}\n[dev] Site:   http://localhost:${WEB_PORT}/index.html\n[dev] Ctrl+C stops everything.\n`)
    openBrowser(studio)
  } else {
    // tauri-build needs a sidecar binary to exist even though dev mode doesn't launch it.
    execFileSync('node', [join(root, 'scripts/build-sidecar.mjs'), '--if-missing'], { stdio: 'inherit' })
    start('tauri', 'npm', ['run', 'tauri', '--workspace', 'apps/desktop', '--', 'dev'], {
      env: { ...process.env, JOURNEY_DEV_URL: studio },
    })
  }
} else {
  console.error(`Unknown mode '${mode}'. Use: browser (default), tauri, or sidecar.`)
  process.exit(2)
}
