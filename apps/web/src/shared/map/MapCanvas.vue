<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { Map as MlMap, NavigationControl, type ErrorEvent } from 'maplibre-gl'
import 'maplibre-gl/dist/maplibre-gl.css'
import { useTheme } from '@shared/theme/useTheme'
import { basemapStyle, registerPmtiles, type Bounds } from './basemap'

/**
 * One offline map. Re-created when the file or the theme changes; the parent adds its overlays
 * (areas, photos, route…) in the `ready` handler each time.
 */
const props = withDefaults(defineProps<{
  fileUrl: string | null
  bounds: Bounds | null
  /** Extra room around the file's box the reader can pan into. */
  maxZoom?: number
  label: string
  interactive?: boolean
}>(), { maxZoom: 17, interactive: true })

const emit = defineEmits<{ ready: [map: MlMap]; failed: [] }>()

const el = ref<HTMLDivElement | null>(null)
const failed = ref(false)
let map: MlMap | null = null
const { theme } = useTheme()
// MapLibre only notices window resizes; layouts (grids, panels opening) change the box too.
const resizer = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(() => map?.resize())

function create() {
  if (!el.value) return
  map?.remove()
  failed.value = false
  registerPmtiles()
  map = new MlMap({
    container: el.value,
    style: basemapStyle(props.fileUrl),
    bounds: props.bounds ?? undefined,
    fitBoundsOptions: { padding: 24 },
    center: props.bounds ? undefined : [0, 20],
    zoom: props.bounds ? undefined : 1,
    maxZoom: props.maxZoom,
    attributionControl: { compact: false },
    // Chinese, Japanese and Korean labels use the computer's fonts; no download needed.
    localIdeographFontFamily: 'sans-serif',
    interactive: props.interactive,
    cooperativeGestures: false,
    dragRotate: false,
    pitchWithRotate: false,
  })
  map.touchZoomRotate.disableRotation()
  if (props.interactive) map.addControl(new NavigationControl({ showCompass: false }), 'top-right')
  let loaded = false
  map.on('error', (e: ErrorEvent) => {
    // The map file couldn't be read (e.g. a web host that can't serve it in pieces): let the page fall back.
    if (!loaded && (e as ErrorEvent & { sourceId?: string }).sourceId === 'protomaps') emit('failed')
    // A missing glyph range only loses a few characters; a missing map file is worth saying.
    const status = (e.error as { status?: number } | undefined)?.status
    if (status === 404 && String(e.error?.message ?? '').includes('/api/maps/')) failed.value = true
  })
  const created = map
  map.on('load', () => {
    loaded = true
    if (map === created) emit('ready', created)
  })
}

onMounted(() => {
  create()
  if (el.value) resizer?.observe(el.value)
})
watch(() => [props.fileUrl, theme.value], create)
watch(() => props.bounds, (b) => {
  if (b && map) map.fitBounds(b, { padding: 24, animate: false })
})
onBeforeUnmount(() => {
  resizer?.disconnect()
  map?.remove()
  map = null
})
</script>

<template>
  <div class="map-canvas">
    <div ref="el" class="map-el" role="region" :aria-label="label" />
    <p v-if="failed" class="map-missing" role="status">
      The offline map file is missing from the library folder. Download the map again from Areas &amp; transfers.
    </p>
  </div>
</template>

<style scoped>
.map-canvas {
  position: relative;
  width: 100%;
  height: 100%;
  min-height: 280px;
  border-radius: var(--r-card);
  overflow: hidden;
  background: var(--map-land);
}
.map-el {
  position: absolute;
  inset: 0;
}
.map-missing {
  position: absolute;
  left: 12px;
  right: 12px;
  bottom: 36px;
  margin: 0;
  padding: 10px 12px;
  background: var(--card);
  color: var(--ink);
  border: 1px solid var(--line);
  border-radius: var(--r-card);
  font: 500 14px/1.4 var(--f-ui);
}
:deep(.maplibregl-ctrl-attrib) {
  font: 12px/1.4 var(--f-ui);
}
:deep(.maplibregl-ctrl-group button) {
  width: 44px;
  height: 44px;
}
</style>
