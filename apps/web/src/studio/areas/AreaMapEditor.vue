<script setup lang="ts">
import { computed, onBeforeUnmount, reactive, ref, shallowRef, watch } from 'vue'
import type { Map as MlMap, MapLayerMouseEvent } from 'maplibre-gl'
import { TerraDraw, TerraDrawPolygonMode, TerraDrawSelectMode } from 'terra-draw'
import { TerraDrawMapLibreGLAdapter } from 'terra-draw-maplibre-gl-adapter'
import { api, toUserError, type UserFacingError } from '@shared/api/client'
import type { Area, AreaInput, Chapter, MapFileInfo } from '@shared/api/types'
import { useTerms } from '@shared/terms/useTerms'
import MapCanvas from '@shared/map/MapCanvas.vue'
import { AREA_COLORS, boundsOf } from '@shared/map/basemap'
import { parsePolygon, setAreas } from '@shared/map/overlays'

/**
 * Draw, reshape, rename and recolour areas on the offline city map. Saved areas are drawn by our
 * own layer; only the one being drawn or edited lives in terra-draw.
 */
const props = defineProps<{
  areas: Area[]
  chapters: Chapter[]
  cityFile: MapFileInfo
}>()
const emit = defineEmits<{ changed: [] }>()

const { t } = useTerms()
type Mode = 'view' | 'drawing' | 'editing'
const mode = ref<Mode>('view')
const editingId = ref<string | null>(null)
const drawnId = ref<string | null>(null)
const selectedId = ref<string | null>(null)
const confirmDeleteId = ref<string | null>(null)
const form = reactive({ name: '', color: AREA_COLORS[0]!.value })
const error = ref<UserFacingError | null>(null)
const saving = ref(false)
const map = shallowRef<MlMap | null>(null)
let draw: TerraDraw | null = null

const chaptersById = computed(() => new Map(props.chapters.map((c) => [c.id, c])))
const bounds = computed(() => boundsOf(props.cityFile))

function caption(a: Area): string {
  const names = a.chapterIds.map((id) => chaptersById.value.get(id)?.name).filter(Boolean)
  const photos = a.photos ? `${a.photos} photo${a.photos === 1 ? '' : 's'}` : ''
  return [names.join(', '), photos].filter(Boolean).join(' · ')
}

function redraw() {
  const m = map.value
  if (!m) return
  setAreas(m, props.areas
    .filter((a) => a.id !== editingId.value)
    .map((a) => ({ ...a, caption: caption(a), selected: a.id === selectedId.value, dim: mode.value !== 'view' })))
}

function onReady(m: MlMap) {
  map.value = m
  draw?.stop()
  draw = new TerraDraw({
    adapter: new TerraDrawMapLibreGLAdapter({ map: m }),
    modes: [
      new TerraDrawPolygonMode({
        styles: { fillColor: form.color as `#${string}`, outlineColor: form.color as `#${string}`, fillOpacity: 0.25, outlineWidth: 2 },
      }),
      new TerraDrawSelectMode({
        flags: {
          polygon: { feature: { draggable: true, coordinates: { midpoints: true, draggable: true, deletable: true } } },
        },
        styles: { selectedPolygonColor: form.color as `#${string}`, selectedPolygonOutlineColor: form.color as `#${string}`, selectedPolygonFillOpacity: 0.25 },
      }),
    ],
  })
  draw.start()
  draw.on('finish', (id, ctx) => {
    if (ctx.action === 'draw' && mode.value === 'drawing') {
      drawnId.value = String(id)
      // Straight on to adjusting corners, while the name and colour are filled in.
      draw?.setMode('select')
      draw?.selectFeature(id)
    }
  })
  m.on('click', 'areas-fill', (e: MapLayerMouseEvent) => {
    if (mode.value !== 'view') return
    const id = e.features?.[0]?.properties?.id as string | undefined
    if (id) selectedId.value = id
  })
  m.on('mouseenter', 'areas-fill', () => { if (mode.value === 'view') m.getCanvas().style.cursor = 'pointer' })
  m.on('mouseleave', 'areas-fill', () => { m.getCanvas().style.cursor = '' })
  redraw()
}

function resetDraw() {
  if (!draw) return
  draw.clear()
  draw.setMode('static')
}

function startDrawing() {
  error.value = null
  selectedId.value = null
  editingId.value = null
  drawnId.value = null
  form.name = ''
  form.color = AREA_COLORS[props.areas.length % AREA_COLORS.length]!.value
  mode.value = 'drawing'
  resetDraw()
  draw?.updateModeOptions<typeof TerraDrawPolygonMode>('polygon', { styles: { fillColor: form.color as `#${string}`, outlineColor: form.color as `#${string}`, fillOpacity: 0.25 } })
  draw?.setMode('polygon')
}

function startEditing(a: Area) {
  const geometry = parsePolygon(a.polygonGeoJson)
  if (!geometry || !draw) return
  error.value = null
  confirmDeleteId.value = null
  mode.value = 'editing'
  editingId.value = a.id
  selectedId.value = a.id
  form.name = a.name
  form.color = a.color
  resetDraw()
  const id = crypto.randomUUID()
  draw.addFeatures([{ id, type: 'Feature', geometry, properties: { mode: 'polygon' } }])
  drawnId.value = id
  draw.setMode('select')
  draw.selectFeature(id)
  const ring = geometry.coordinates[0] ?? []
  const lons = ring.map((p) => p[0]!)
  const lats = ring.map((p) => p[1]!)
  map.value?.fitBounds([[Math.min(...lons), Math.min(...lats)], [Math.max(...lons), Math.max(...lats)]], { padding: 80, maxZoom: 16 })
}

function cancel() {
  mode.value = 'view'
  editingId.value = null
  drawnId.value = null
  resetDraw()
}

async function save() {
  const feature = drawnId.value && draw ? draw.getSnapshotFeature(drawnId.value) : undefined
  if (!feature || feature.geometry.type !== 'Polygon') {
    error.value = { whatHappened: 'The outline isn’t finished yet.', whatToDo: 'Click the first corner again to close the shape.' } as UserFacingError
    return
  }
  const body: AreaInput = { name: form.name, color: form.color, polygonGeoJson: JSON.stringify(feature.geometry) }
  saving.value = true
  try {
    if (editingId.value) await api.put<Area>(`/api/areas/${editingId.value}`, body)
    else await api.post<Area>('/api/areas', body)
    cancel()
    emit('changed')
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    saving.value = false
  }
}

async function remove(a: Area) {
  try {
    await api.del(`/api/areas/${a.id}`)
    confirmDeleteId.value = null
    if (selectedId.value === a.id) selectedId.value = null
    emit('changed')
  } catch (e) {
    error.value = toUserError(e)
  }
}

watch(() => [props.areas, props.chapters, selectedId.value, mode.value, editingId.value], redraw)
watch(() => form.color, (c) => {
  draw?.updateModeOptions<typeof TerraDrawSelectMode>('select', { styles: { selectedPolygonColor: c as `#${string}`, selectedPolygonOutlineColor: c as `#${string}`, selectedPolygonFillOpacity: 0.25 } })
})

onBeforeUnmount(() => {
  draw?.stop()
  draw = null
})
</script>

<template>
  <div class="area-editor">
    <div class="map-wrap">
      <MapCanvas :file-url="cityFile.url" :bounds="bounds" :label="`Map of the ${t('places')}`" @ready="onReady" />
      <p v-if="mode === 'drawing' && !drawnId" class="map-hint" role="status">
        Click each corner of the {{ t('place') }} on the map. Click the first corner again to finish.
      </p>
      <p v-else-if="mode !== 'view'" class="map-hint" role="status">
        Drag the corners to adjust the outline. Drag a small dot between corners to add one.
      </p>
    </div>

    <aside class="side">
      <div v-if="error" class="card problem" role="alert">
        <strong>{{ error.whatHappened }}</strong>
        <span>{{ error.whatToDo }}</span>
      </div>

      <form v-if="mode !== 'view'" class="card form" @submit.prevent="save">
        <h2>{{ editingId ? `Edit ${form.name}` : `New ${t('place')}` }}</h2>
        <div class="field">
          <label for="area-name">Name</label>
          <input id="area-name" v-model="form.name" class="input" maxlength="200" required />
        </div>
        <fieldset class="colors">
          <legend>Colour</legend>
          <label v-for="c in AREA_COLORS" :key="c.value" class="swatch" :title="c.name">
            <input v-model="form.color" type="radio" name="area-color" :value="c.value" />
            <span :style="{ background: c.value }" aria-hidden="true" />
            <span class="sr-only">{{ c.name }}</span>
          </label>
        </fieldset>
        <div class="actions">
          <button type="submit" class="btn btn-primary" :disabled="saving || (mode === 'drawing' && !drawnId)">Save {{ t('place') }}</button>
          <button type="button" class="btn btn-secondary" @click="cancel">Cancel</button>
        </div>
      </form>
      <button v-else type="button" class="btn btn-primary" @click="startDrawing">Draw a new {{ t('place') }}</button>

      <ul class="areas" :aria-label="t('places', { capitalize: true })">
        <li v-for="a in areas" :key="a.id" class="card area" :class="{ selected: a.id === selectedId }">
          <span class="dot" :style="{ background: a.color }" aria-hidden="true" />
          <div class="info">
            <strong>{{ a.name }}</strong>
            <span class="secondary">{{ caption(a) || `Not linked to a ${t('chapter')} yet` }}</span>
          </div>
          <div v-if="mode === 'view'" class="actions">
            <button type="button" class="btn btn-secondary" :aria-label="`Edit ${a.name}`" @click="startEditing(a)">Edit</button>
            <button v-if="confirmDeleteId !== a.id" type="button" class="btn btn-secondary" :aria-label="`Delete ${a.name}`" @click="confirmDeleteId = a.id">Delete</button>
            <button v-else type="button" class="btn btn-primary" @click="remove(a)">Yes, delete {{ a.name }}</button>
          </div>
        </li>
        <li v-if="areas.length === 0" class="secondary empty">
          No {{ t('places') }} yet. Draw the first one, then pick it for a {{ t('chapter') }} below.
        </li>
      </ul>
    </aside>
  </div>
</template>

<style scoped>
.area-editor { display: grid; grid-template-columns: minmax(0, 1fr) 320px; gap: 16px; align-items: start; }
@media (max-width: 900px) { .area-editor { grid-template-columns: 1fr; } }
.map-wrap { position: relative; height: 520px; }
.map-hint {
  position: absolute; left: 12px; top: 12px; right: 70px; margin: 0; padding: 8px 12px;
  background: var(--card); color: var(--ink); border: 1px solid var(--line); border-radius: var(--r-card);
  font: 500 14px/1.4 var(--f-ui);
}
.side { display: grid; gap: 12px; }
.problem { display: grid; gap: 4px; border-color: var(--accent); }
.form { display: grid; gap: 12px; }
.form h2 { margin: 0; font: 600 18px/1.3 var(--f-ui); }
.colors { border: 0; margin: 0; padding: 0; display: flex; flex-wrap: wrap; gap: 6px; }
.colors legend { font: 600 16px/1.3 var(--f-ui); margin-bottom: 6px; }
.swatch { position: relative; width: 44px; height: 44px; display: grid; place-items: center; cursor: pointer; }
.swatch input { position: absolute; opacity: 0; inset: 0; margin: 0; cursor: pointer; }
.swatch span[aria-hidden] { width: 30px; height: 30px; border-radius: 50%; border: 3px solid transparent; box-shadow: 0 0 0 1px var(--line); }
.swatch input:checked + span { border-color: var(--card); box-shadow: 0 0 0 3px var(--ink); }
.swatch input:focus-visible + span { outline: 2px solid var(--accent); outline-offset: 3px; }
.areas { list-style: none; margin: 0; padding: 0; display: grid; gap: 8px; }
.area { display: grid; grid-template-columns: auto 1fr; gap: 6px 10px; align-items: center; }
.area.selected { border-color: var(--ink); }
.area .actions { grid-column: 1 / -1; display: flex; gap: 8px; flex-wrap: wrap; }
.dot { width: 14px; height: 14px; border-radius: 50%; }
.info { display: grid; gap: 2px; }
.actions { display: flex; gap: 8px; flex-wrap: wrap; }
.empty { padding: 8px 0; }
</style>
