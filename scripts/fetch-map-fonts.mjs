#!/usr/bin/env node
// Downloads the map label fonts (Noto Sans glyph ranges, SIL OFL) used by the Protomaps style into
// apps/web/public/map-assets/fonts/, so maps never load fonts from the internet. The output is
// committed; run this only to change the ranges.
//
//   node scripts/fetch-map-fonts.mjs
//
// Ranges cover Latin, Latin Extended, IPA, Greek, Cyrillic, Armenian, Vietnamese, punctuation,
// symbols and full-width forms. Chinese, Japanese and Korean labels are drawn with the computer's
// own fonts (MapLibre localIdeographFontFamily), so they need no files here.
import { mkdirSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const out = join(root, 'apps/web/public/map-assets/fonts')
const base = 'https://raw.githubusercontent.com/protomaps/basemaps-assets/main/fonts/'
const stacks = ['Noto Sans Regular', 'Noto Sans Medium', 'Noto Sans Italic']
const ranges = ['0-255', '256-511', '512-767', '768-1023', '1024-1279', '1280-1535', '7680-7935', '8192-8447', '8448-8703', '65280-65535']

async function get(path) {
  const res = await fetch(base + path.split('/').map(encodeURIComponent).join('/'), { headers: { 'user-agent': 'journey-studio-build' } })
  if (!res.ok) throw new Error(`${path}: HTTP ${res.status}`)
  return Buffer.from(await res.arrayBuffer())
}

let total = 0
for (const stack of stacks) {
  mkdirSync(join(out, stack), { recursive: true })
  for (const range of ranges) {
    const bytes = await get(`${stack}/${range}.pbf`)
    writeFileSync(join(out, stack, `${range}.pbf`), bytes)
    total += bytes.length
  }
}
writeFileSync(join(out, 'OFL.txt'), await get('OFL.txt'))
console.log(`fetch-map-fonts: ${stacks.length * ranges.length} files, ${(total / 1024 / 1024).toFixed(1)} MB → ${out}`)
