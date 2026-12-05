<script setup lang="ts">
import { ref, watch } from 'vue'
import { api } from '@shared/api/client'
import type { Place } from '@shared/api/types'

/**
 * Search the offline place list (no internet) and pick one. Shows the picked place's full name;
 * typing again starts a new search.
 */
const props = defineProps<{
  id: string
  label: string
  hint?: string
  /** What's picked now, shown as the field's text. */
  current?: string | null
}>()

const emit = defineEmits<{ pick: [place: Place] }>()

const query = ref(props.current ?? '')
const results = ref<Place[]>([])
const open = ref(false)
const searching = ref(false)
const failed = ref(false)
let timer: ReturnType<typeof setTimeout> | undefined
let seq = 0

watch(() => props.current, (c) => {
  if (c && !open.value) query.value = c
})

function onInput() {
  open.value = true
  clearTimeout(timer)
  timer = setTimeout(search, 200)
}

async function search() {
  const q = query.value.trim()
  const mine = ++seq
  if (q.length < 2) {
    results.value = []
    return
  }
  searching.value = true
  try {
    const found = await api.get<Place[]>(`/api/places?q=${encodeURIComponent(q)}`)
    if (mine === seq) {
      results.value = found
      failed.value = false
    }
  } catch {
    if (mine === seq) failed.value = true
  } finally {
    if (mine === seq) searching.value = false
  }
}

function choose(p: Place) {
  query.value = p.label
  open.value = false
  results.value = []
  emit('pick', p)
}

function onKey(e: KeyboardEvent) {
  if (e.key === 'Escape') open.value = false
  if (e.key === 'Enter' && results.value[0]) {
    e.preventDefault()
    choose(results.value[0])
  }
}
</script>

<template>
  <div class="field place-picker">
    <label :for="id">{{ label }}</label>
    <input
      :id="id"
      v-model="query"
      class="input"
      type="search"
      autocomplete="off"
      :aria-describedby="hint ? `${id}-hint` : undefined"
      :aria-expanded="open && results.length > 0"
      :aria-controls="`${id}-list`"
      @input="onInput"
      @keydown="onKey"
    />
    <span v-if="hint" :id="`${id}-hint`" class="hint">{{ hint }}</span>
    <ul v-if="open && results.length" :id="`${id}-list`" class="results" role="list">
      <li v-for="p in results" :key="`${p.label}|${p.lat}|${p.lon}`">
        <button type="button" class="result" @click="choose(p)">{{ p.label }}</button>
      </li>
    </ul>
    <p v-else-if="open && !searching && query.trim().length >= 2 && !failed" class="hint" role="status">
      No place by that name in the list. Try the nearest town, or check the spelling.
    </p>
    <p v-if="failed" class="hint" role="status">The place list didn't answer. Try again.</p>
  </div>
</template>

<style scoped>
.place-picker {
  position: relative;
}
.results {
  list-style: none;
  margin: 4px 0 0;
  padding: 4px;
  background: var(--card);
  border: 1px solid var(--line);
  border-radius: var(--r-card);
  max-height: 260px;
  overflow: auto;
}
.result {
  display: block;
  width: 100%;
  min-height: 44px;
  padding: 8px 10px;
  text-align: left;
  font: 500 15px/1.3 var(--f-ui);
  color: var(--ink);
  background: none;
  border: 0;
  border-radius: 6px;
  cursor: pointer;
}
.result:hover,
.result:focus-visible {
  background: var(--tint);
  color: var(--on-tint);
}
</style>
