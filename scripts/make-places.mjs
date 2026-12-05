#!/usr/bin/env node
// Builds the offline place list (apps/api/Journey.Core/Places/places.tsv.gz) from GeoNames
// (https://download.geonames.org/export/dump/, CC BY 4.0 — credit "GeoNames"). Run it rarely; the
// output is committed so builds and the app never need the network for place names.
//
//   node scripts/make-places.mjs
//
// Columns: name, ascii name, region, country, country code, lat, lon, population, time zone.
// Sorted by population (largest first) so search can stop early.
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { gzipSync, inflateRawSync } from 'node:zlib'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const out = join(root, 'apps/api/Journey.Core/Places/places.tsv.gz')
const base = 'https://download.geonames.org/export/dump/'
const work = mkdtempSync(join(tmpdir(), 'geonames-'))

async function download(name) {
  const res = await fetch(base + name, { headers: { 'user-agent': 'journey-studio-build' } })
  if (!res.ok) throw new Error(`${name}: HTTP ${res.status}`)
  const path = join(work, name)
  writeFileSync(path, Buffer.from(await res.arrayBuffer()))
  return path
}

/** Reads one file out of a zip (stored or deflated) without needing an unzip tool. */
function unzipEntry(zipPath, name) {
  const buf = readFileSync(zipPath)
  let eocd = buf.length - 22
  while (eocd >= 0 && buf.readUInt32LE(eocd) !== 0x06054b50) eocd--
  if (eocd < 0) throw new Error('not a zip file')
  let p = buf.readUInt32LE(eocd + 16)
  const count = buf.readUInt16LE(eocd + 10)
  for (let i = 0; i < count; i++) {
    const method = buf.readUInt16LE(p + 10)
    const size = buf.readUInt32LE(p + 20)
    const nameLen = buf.readUInt16LE(p + 28)
    const extraLen = buf.readUInt16LE(p + 30)
    const commentLen = buf.readUInt16LE(p + 32)
    const local = buf.readUInt32LE(p + 42)
    const entry = buf.toString('utf8', p + 46, p + 46 + nameLen)
    if (entry === name) {
      const start = local + 30 + buf.readUInt16LE(local + 26) + buf.readUInt16LE(local + 28)
      const data = buf.subarray(start, start + size)
      return method === 0 ? data : inflateRawSync(data)
    }
    p += 46 + nameLen + extraLen + commentLen
  }
  throw new Error(`${name} not found in ${zipPath}`)
}

const clean = (s) => s.replaceAll('\t', ' ').replaceAll('\n', ' ').trim()

try {
  const zip = await download('cities1000.zip')
  const cities = unzipEntry(zip, 'cities1000.txt').toString('utf8')
  const admin1 = new Map(
    readFileSync(await download('admin1CodesASCII.txt'), 'utf8')
      .split('\n')
      .filter(Boolean)
      .map((l) => l.split('\t'))
      .map(([code, name]) => [code, name]),
  )
  const countries = new Map(
    readFileSync(await download('countryInfo.txt'), 'utf8')
      .split('\n')
      .filter((l) => l && !l.startsWith('#'))
      .map((l) => l.split('\t'))
      .map((c) => [c[0], c[4]]),
  )

  const rows = cities
    .split('\n')
    .filter(Boolean)
    .map((l) => l.split('\t'))
    .map((f) => ({
      name: clean(f[1]),
      ascii: clean(f[2]),
      region: clean(admin1.get(`${f[8]}.${f[10]}`) ?? ''),
      country: clean(countries.get(f[8]) ?? f[8]),
      cc: f[8],
      lat: Number(f[4]).toFixed(4),
      lon: Number(f[5]).toFixed(4),
      pop: Number(f[14]) || 0,
      tz: f[17] ?? '',
    }))
    .sort((a, b) => b.pop - a.pop || a.name.localeCompare(b.name))

  const header = `# GeoNames cities1000 (CC BY 4.0, https://www.geonames.org/), built ${new Date().toISOString().slice(0, 10)}\n`
  const body = rows.map((r) => [r.name, r.ascii === r.name ? '' : r.ascii, r.region, r.country, r.cc, r.lat, r.lon, r.pop, r.tz].join('\t')).join('\n')
  const gz = gzipSync(Buffer.from(header + body + '\n', 'utf8'), { level: 9 })
  writeFileSync(out, gz)
  console.log(`make-places: ${rows.length} places, ${(gz.length / 1024 / 1024).toFixed(1)} MB → ${out}`)
} finally {
  rmSync(work, { recursive: true, force: true })
}
