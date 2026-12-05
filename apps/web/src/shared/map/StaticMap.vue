<script setup lang="ts">
import { computed } from 'vue'
import type { MapPicture } from '@shared/site/types'
import { ATTRIBUTION } from './basemap'
import type { AreaShape, CountPoint } from './overlays'
import { parsePolygon } from './overlays'
import { onPicture, project } from './project'

/**
 * A picture of the map (made by the studio at export time) with the areas, photo counts, starred
 * hallmarks and route drawn on top. Used where the zoomable map can't run: a site opened straight
 * from a folder or USB stick, or a browser without WebGL.
 */
export interface StaticStar {
  key: string
  lat: number
  lon: number
  label: string
}
export interface StaticStop {
  key: string
  lat: number
  lon: number
  name: string
  planned: boolean
  showName: boolean
}

const props = defineProps<{
  picture: MapPicture
  url: string
  label: string
  areas?: AreaShape[]
  points?: CountPoint[]
  stars?: StaticStar[]
  route?: StaticStop[]
}>()
const emit = defineEmits<{ area: [id: string]; star: [key: string] }>()

const W = 1000
const H = computed(() => (W * props.picture.height) / props.picture.width)
const at = (lon: number, lat: number) => project(props.picture, lon, lat)

const shapes = computed(() => (props.areas ?? []).map((a) => {
  const ring = parsePolygon(a.polygonGeoJson)?.coordinates[0] ?? []
  const pts = ring.map(([lon, lat]) => at(lon!, lat!))
  return {
    a,
    points: pts.map((p) => `${(p.x * W) / 100},${(p.y * H.value) / 100}`).join(' '),
    label: at(a.lon, a.lat),
  }
}))
const counts = computed(() => (props.points ?? []).filter((p) => p.count > 0).map((p) => ({ p, pos: at(p.lon, p.lat) })).filter((x) => onPicture(x.pos)))
const stars = computed(() => (props.stars ?? []).map((s) => ({ s, pos: at(s.lon, s.lat) })).filter((x) => onPicture(x.pos)))
const legs = computed(() => {
  const stops = props.route ?? []
  return stops.slice(1).map((b, i) => {
    const a = stops[i]!
    const pa = at(a.lon, a.lat)
    const pb = at(b.lon, b.lat)
    return { key: `${a.key}-${b.key}`, planned: b.planned, x1: (pa.x * W) / 100, y1: (pa.y * H.value) / 100, x2: (pb.x * W) / 100, y2: (pb.y * H.value) / 100 }
  })
})
const stops = computed(() => (props.route ?? []).map((s) => ({ s, pos: at(s.lon, s.lat) })))
</script>

<template>
  <div class="static-map" role="region" :aria-label="label" :style="{ aspectRatio: `${picture.width} / ${picture.height}` }">
    <img :src="url" alt="" />
    <svg :viewBox="`0 0 ${W} ${H}`" preserveAspectRatio="none" aria-hidden="true">
      <polygon v-for="sh in shapes" :key="sh.a.id" :points="sh.points" class="area" :class="{ selected: sh.a.selected }"
               :style="{ fill: sh.a.color, stroke: sh.a.color }" @click="emit('area', sh.a.id)" />
      <line v-for="l in legs" :key="l.key" :x1="l.x1" :y1="l.y1" :x2="l.x2" :y2="l.y2" class="leg" :class="{ planned: l.planned }" />
    </svg>
    <span v-for="sh in shapes" :key="`l-${sh.a.id}`" class="area-label" :style="{ left: `${sh.label.x}%`, top: `${sh.label.y}%` }" aria-hidden="true">
      {{ sh.a.name }}<template v-if="sh.a.caption"><br /><small>{{ sh.a.caption }}</small></template>
    </span>
    <span v-for="c in counts" :key="c.p.key" class="count" :class="{ exact: c.p.exact }" :style="{ left: `${c.pos.x}%`, top: `${c.pos.y}%` }" aria-hidden="true">{{ c.p.count }}</span>
    <template v-for="st in stops" :key="st.s.key">
      <span class="stop-dot" :style="{ left: `${st.pos.x}%`, top: `${st.pos.y}%` }" aria-hidden="true" />
      <span v-if="st.s.showName" class="stop" :class="{ planned: st.s.planned }" :style="{ left: `${st.pos.x}%`, top: `${st.pos.y}%` }">{{ st.s.name }}</span>
    </template>
    <button v-for="x in stars" :key="x.s.key" type="button" class="star-marker" :style="{ left: `${x.pos.x}%`, top: `${x.pos.y}%` }"
            :aria-label="x.s.label" @click="emit('star', x.s.key)">★</button>
    <span class="attribution">{{ ATTRIBUTION }}</span>
  </div>
</template>

<style scoped>
.static-map { position: relative; width: 100%; border-radius: var(--r-card); overflow: hidden; background: var(--map-land); }
.static-map img, .static-map svg { position: absolute; inset: 0; width: 100%; height: 100%; display: block; }
.area { fill-opacity: 0.2; stroke-width: 2; vector-effect: non-scaling-stroke; cursor: pointer; }
.area.selected { fill-opacity: 0.34; stroke-width: 3.5; }
.leg { stroke: var(--accent); stroke-width: 3; vector-effect: non-scaling-stroke; stroke-linecap: round; }
.leg.planned { stroke: var(--upcoming); stroke-dasharray: 6 6; }
.area-label {
  position: absolute; transform: translate(-50%, calc(-100% - 18px)); text-align: center; white-space: nowrap; pointer-events: none;
  font: 600 14px/1.3 var(--f-ui); color: var(--ink);
  text-shadow: 0 0 3px var(--page), 0 0 3px var(--page), 0 0 3px var(--page);
}
.area-label small { font-weight: 500; font-size: 14px; }
.count {
  position: absolute; transform: translate(-50%, -50%); min-width: 26px; height: 26px; padding: 0 6px; border-radius: 999px;
  display: grid; place-items: center; border: 2px solid var(--accent); background: var(--card); color: var(--ink);
  font: 700 14px/1 var(--f-ui);
}
.count.exact { background: var(--accent); color: var(--on-accent); }
.stop-dot { position: absolute; width: 12px; height: 12px; transform: translate(-50%, -50%); border-radius: 50%; background: var(--accent); border: 2px solid var(--card); }
.stop {
  position: absolute; transform: translate(10px, -50%); padding: 3px 8px; border-radius: 999px; white-space: nowrap;
  background: var(--card); color: var(--ink); border: 1px solid var(--line); font: 600 14px/1.2 var(--f-ui);
}
.stop.planned { color: var(--ink-2); border-style: dashed; }
.star-marker {
  position: absolute; transform: translate(-50%, -50%); width: 34px; height: 34px; border-radius: 50%; border: 2px solid var(--card);
  background: var(--star); color: var(--star-ink); font: 700 18px/1 var(--f-ui); cursor: pointer; box-shadow: 0 2px 6px rgba(0, 0, 0, 0.25);
}
.star-marker:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.attribution {
  position: absolute; right: 0; bottom: 0; padding: 2px 8px; background: color-mix(in srgb, var(--card) 85%, transparent);
  color: var(--ink); font: 500 12px/1.4 var(--f-ui);
}
</style>
