<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import { api, toUserError, type UserFacingError } from '@shared/api/client'
import type { MediaItem } from '@shared/api/types'
import { useLibraryStore } from '../libraryStore'
import { formatRange, groupByWeek } from '../inbox/groupByWeek'

/** A modal for choosing photos from the library (grouped by week, newest first). */
const props = defineProps<{ open: boolean; title: string; exclude?: string[]; focusWeek?: number | null }>()
const emit = defineEmits<{ close: []; pick: [ids: string[]] }>()

const library = useLibraryStore()
const dialog = ref<HTMLDialogElement | null>(null)
const items = ref<MediaItem[]>([])
const chosen = ref<Set<string>>(new Set())
const loading = ref(false)
const error = ref<UserFacingError | null>(null)

const available = computed(() => items.value.filter((m) => !(props.exclude ?? []).includes(m.id)))
const groups = computed(() => groupByWeek(available.value, library.status?.journey?.startDate ?? null))

watch(() => props.open, async (open) => {
  if (!open) {
    dialog.value?.close()
    return
  }
  chosen.value = new Set()
  dialog.value?.showModal()
  loading.value = true
  try {
    items.value = await api.get<MediaItem[]>('/api/media')
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    loading.value = false
  }
  if (props.focusWeek != null) {
    await nextTick()
    dialog.value?.querySelector(`[data-week="${props.focusWeek}"]`)?.scrollIntoView({ block: 'start' })
  }
})

function toggle(id: string) {
  const next = new Set(chosen.value)
  if (next.has(id)) next.delete(id)
  else next.add(id)
  chosen.value = next
}

function done() {
  emit('pick', [...chosen.value])
  emit('close')
}

function weekTitle(week: number | null, from: string | null, to: string | null) {
  if (week === null) return 'No date'
  return from && to ? `Week ${week} · ${formatRange(from, to)}` : `Week ${week}`
}
</script>

<template>
  <dialog ref="dialog" class="picker" :aria-label="title" @close="emit('close')">
    <header class="picker-head">
      <h2>{{ title }}</h2>
      <button type="button" class="btn btn-secondary" @click="emit('close')">Cancel</button>
    </header>
    <div class="picker-body">
      <div v-if="error" class="problem" role="alert"><strong>{{ error.whatHappened }}</strong> {{ error.whatToDo }}</div>
      <p v-if="loading" class="secondary">Loading…</p>
      <p v-else-if="available.length === 0" class="secondary">There are no other photos in the library yet. Add some from the Inbox first.</p>
      <section v-for="g in groups" :key="g.key" :data-week="g.week ?? ''" :aria-label="weekTitle(g.week, g.from, g.to)">
        <h3>{{ weekTitle(g.week, g.from, g.to) }}</h3>
        <div class="tiles">
          <button v-for="m in g.items" :key="m.id" type="button" class="tile" :class="{ selected: chosen.has(m.id) }"
                  :aria-pressed="chosen.has(m.id)" :aria-label="m.caption || m.originalFileName" @click="toggle(m.id)">
            <img v-if="m.hasPreview" :src="`/api/media/${m.id}/thumb`" alt="" loading="lazy" decoding="async" />
            <span v-else class="ph">{{ m.kind }}</span>
            <span v-if="chosen.has(m.id)" class="tick" aria-hidden="true">✓</span>
          </button>
        </div>
      </section>
    </div>
    <footer class="picker-foot">
      <button type="button" class="btn btn-primary" :disabled="chosen.size === 0" @click="done">
        {{ chosen.size === 0 ? 'Choose photos' : `Add ${chosen.size} item${chosen.size === 1 ? '' : 's'}` }}
      </button>
    </footer>
  </dialog>
</template>

<style scoped>
.picker {
  width: min(960px, 94vw); max-height: 88vh; padding: 0; border: 1px solid var(--line); border-radius: var(--r-card);
  background: var(--page); color: var(--ink);
}
.picker[open] { display: grid; grid-template-rows: auto minmax(0, 1fr) auto; }
.picker::backdrop { background: rgb(0 0 0 / .45); }
.picker-head, .picker-foot { display: flex; justify-content: space-between; align-items: center; gap: 12px; padding: 16px 20px; }
.picker-head { border-bottom: 1px solid var(--line); }
.picker-head h2 { margin: 0; font: 600 20px/1.2 var(--f-ui); }
.picker-foot { border-top: 1px solid var(--line); justify-content: flex-end; }
.picker-body { overflow: auto; padding: 8px 20px 20px; }
h3 { font: 600 16px/1.3 var(--f-ui); margin: 16px 0 8px; }
.tiles { display: grid; grid-template-columns: repeat(auto-fill, minmax(112px, 1fr)); gap: 8px; }
.tile {
  position: relative; aspect-ratio: 1; padding: 0; border: 3px solid transparent; border-radius: var(--r-photo);
  background: var(--tint); overflow: hidden; cursor: pointer;
}
.tile img { width: 100%; height: 100%; object-fit: cover; display: block; }
.tile.selected { border-color: var(--accent); }
.tile:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.ph { display: grid; place-items: center; height: 100%; font: 600 14px/1 var(--f-ui); color: var(--ink-2); }
.tick {
  position: absolute; top: 6px; right: 6px; width: 26px; height: 26px; border-radius: 50%; display: grid; place-items: center;
  background: var(--accent); color: var(--on-accent); font: 700 15px/1 var(--f-ui);
}
.problem { margin-bottom: 12px; }
</style>
