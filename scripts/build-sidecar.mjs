#!/usr/bin/env node
// Builds the web UI into the API, publishes the API as a self-contained single-file executable for
// the current (or given) Rust target, and copies it to apps/desktop/src-tauri/binaries/ with the
// target-triple suffix Tauri's externalBin expects.
//
//   node scripts/build-sidecar.mjs [--target <rust-triple>] [--skip-web] [--if-missing]
import { execFileSync } from 'node:child_process'
import { copyFileSync, existsSync, mkdirSync, statSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const args = process.argv.slice(2)
const flag = (name) => args.includes(name)
const option = (name) => { const i = args.indexOf(name); return i >= 0 ? args[i + 1] : undefined }

const RIDS = {
  'x86_64-pc-windows-msvc': 'win-x64',
  'aarch64-pc-windows-msvc': 'win-arm64',
  'aarch64-apple-darwin': 'osx-arm64',
  'x86_64-apple-darwin': 'osx-x64',
  'x86_64-unknown-linux-gnu': 'linux-x64',
}

function hostTriple() {
  const out = execFileSync('rustc', ['-vV'], { encoding: 'utf8' })
  return /host: (\S+)/.exec(out)[1]
}

function run(cmd, cmdArgs, cwd = root) {
  console.log(`> ${cmd} ${cmdArgs.join(' ')}`)
  execFileSync(cmd, cmdArgs, { cwd, stdio: 'inherit', shell: process.platform === 'win32' })
}

const triple = option('--target') ?? hostTriple()
const rid = RIDS[triple]
if (!rid) {
  console.error(`build-sidecar: no .NET runtime identifier known for Rust target '${triple}'.`)
  process.exit(1)
}

const ext = triple.includes('windows') ? '.exe' : ''
const binDir = join(root, 'apps/desktop/src-tauri/binaries')
const dest = join(binDir, `journey-api-${triple}${ext}`)

if (flag('--if-missing') && existsSync(dest)) {
  console.log(`build-sidecar: ${dest} exists, skipping (remove --if-missing to rebuild).`)
  process.exit(0)
}

if (!flag('--skip-web')) {
  run('npm', ['run', 'build:sidecar', '--workspace', 'apps/web'])
  // Vite empties wwwroot; keep the placeholder git tracks.
  writeFileSync(join(root, 'apps/api/Journey.Api/wwwroot/.gitkeep'), 'The built Vue app is written here by scripts/build-sidecar and embedded into journey-api.\n')
}

const publishDir = join(root, 'artifacts/sidecar', rid)
run('dotnet', ['publish', 'apps/api/Journey.Api/Journey.Api.csproj', '-c', 'Release', '-r', rid, '-o', publishDir])

mkdirSync(binDir, { recursive: true })
copyFileSync(join(publishDir, `journey-api${ext}`), dest)
const mb = (statSync(dest).size / 1024 / 1024).toFixed(1)
console.log(`build-sidecar: ${dest} (${mb} MB)`)
