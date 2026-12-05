<script setup lang="ts">
import { computed } from 'vue'
import HallmarkSeal from '@shared/components/HallmarkSeal.vue'
import type { SiteProgress } from '@shared/site/types'
import { useTheme } from '@shared/theme/useTheme'
import { strip } from './homeModel'

/**
 * Progress through the journey. One of the two components the themes draw differently (design
 * handoff): Keepsake as a row of beads with seals over chapters that have a starred hallmark;
 * Starlight as a thin segmented bar with stars and dots on stems.
 */
const props = defineProps<{ progress: SiteProgress; summary: string }>()
const { theme } = useTheme()
const s = computed(() => strip(props.progress))
</script>

<template>
  <div class="strip" :class="theme" role="img" :aria-label="summary">
    <template v-if="theme === 'keepsake'">
      <div class="beads" aria-hidden="true">
        <span v-for="seg in s.segments" :key="seg.id" class="bead-slot" :title="seg.name">
          <span class="seal-slot"><HallmarkSeal v-if="seg.starred" :size="22" /></span>
          <span class="bead" :class="seg.state.toLowerCase()" />
        </span>
      </div>
    </template>
    <template v-else>
      <div class="bar-wrap" aria-hidden="true">
        <span v-for="m in s.marks" :key="m.key" class="stem" :class="{ starred: m.starred }" :style="{ left: `${m.at}%` }" :title="m.title">
          <span v-if="m.starred" class="stem-star">★</span>
          <span v-else class="stem-dot" />
        </span>
        <div class="bar">
          <span v-for="seg in s.segments" :key="seg.id" class="segment" :class="seg.state.toLowerCase()"
                :style="{ left: `${seg.left}%`, width: `calc(${seg.width}% - 2px)` }" :title="seg.name" />
          <span class="today" :style="{ left: `${s.today}%` }" />
        </div>
      </div>
    </template>
  </div>
</template>

<style scoped>
.strip { width: 100%; }
/* Keepsake: beads */
.beads { display: flex; gap: 4px; align-items: flex-end; }
.bead-slot { flex: 1; display: grid; justify-items: center; gap: 4px; min-width: 0; }
.seal-slot { height: 22px; display: grid; place-items: center; }
.bead { width: 100%; height: 14px; border-radius: 999px; background: var(--upcoming); }
.bead.past { background: var(--ink-2); }
.bead.current { background: var(--accent); box-shadow: 0 0 0 3px var(--tint); }
/* Starlight: bar with stems */
.bar-wrap { position: relative; padding-top: 34px; }
.bar { position: relative; height: 10px; }
.segment { position: absolute; top: 0; bottom: 0; border-radius: 3px; background: var(--upcoming); }
.segment.past { background: var(--ink-2); }
.segment.current { background: var(--accent); }
.today { position: absolute; top: -6px; bottom: -6px; width: 3px; margin-left: -1.5px; border-radius: 2px; background: var(--ink); }
.stem { position: absolute; top: 0; bottom: 10px; width: 1px; background: var(--line); display: flex; justify-content: center; }
.stem-star { position: absolute; top: -2px; color: var(--star); font: 700 18px/1 var(--f-ui); }
.stem-dot { position: absolute; top: 6px; width: 8px; height: 8px; border-radius: 50%; background: var(--ink-2); }
</style>
