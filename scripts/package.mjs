#!/usr/bin/env node
// Builds an installer for this OS (or --target <rust-triple>) and copies it to dist/.
// Called by scripts/package.ps1 / package.sh and by release.yml.
//
//   node scripts/package.mjs [--target <rust-triple>] [--debug] [--skip-sidecar]
import { execFileSync } from 'node:child_process'
import { copyFileSync, existsSync, mkdirSync, readdirSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const args = process.argv.slice(2)
const ti = args.indexOf('--target')
const target = ti >= 0 ? args[ti + 1] : undefined
const debug = args.includes('--debug')
const isWin = process.platform === 'win32'

const run = (cmd, cmdArgs) => {
  console.log(`> ${cmd} ${cmdArgs.join(' ')}`)
  execFileSync(cmd, cmdArgs, { cwd: root, stdio: 'inherit', shell: isWin })
}

run('node', ['scripts/sync-config.mjs'])
if (!args.includes('--skip-sidecar')) {
  run('node', ['scripts/build-sidecar.mjs', ...(target ? ['--target', target] : [])])
}

const tauriArgs = ['run', 'tauri', '--workspace', 'apps/desktop', '--', 'build', '--ci']
if (target) tauriArgs.push('--target', target)
if (debug) tauriArgs.push('--debug')
run('npm', tauriArgs)

const profile = debug ? 'debug' : 'release'
const bundleDir = join(root, 'apps/desktop/src-tauri/target', ...(target ? [target] : []), profile, 'bundle')
const dist = join(root, 'dist')
mkdirSync(dist, { recursive: true })

const copied = []
for (const [sub, exts] of [['nsis', ['.exe']], ['msi', ['.msi']], ['dmg', ['.dmg']]]) {
  const dir = join(bundleDir, sub)
  if (!existsSync(dir)) continue
  for (const f of readdirSync(dir)) {
    if (exts.some((e) => f.endsWith(e))) {
      copyFileSync(join(dir, f), join(dist, f))
      copied.push(f)
    }
  }
}

if (copied.length === 0) {
  console.error(`package: no installers found under ${bundleDir}`)
  process.exit(1)
}
console.log(`\npackage: installers in dist/:\n  ${copied.join('\n  ')}`)
if (!process.env.CI) {
  console.log('\nThese builds are unsigned. See docs/decisions/004-signing.md for what testers need to do.')
}
