<script setup lang="ts">
import type { Visibility } from '@shared/api/types'
import { VISIBILITY_OPTIONS } from '../people/labels'

/** Public / Family / Private as a keyboard-friendly radio group. */
const model = defineModel<Visibility>({ required: true })
defineProps<{ legend: string; disabled?: boolean }>()
</script>

<template>
  <fieldset class="vis-group">
    <legend>{{ legend }}</legend>
    <div role="radiogroup" class="vis-options" :aria-label="legend">
      <button v-for="v in VISIBILITY_OPTIONS" :key="v.value" type="button" role="radio" class="vis-option"
              :aria-checked="model === v.value" :disabled="disabled" :title="v.hint" @click="model = v.value">
        {{ v.label }}
      </button>
    </div>
    <p class="secondary small">{{ VISIBILITY_OPTIONS.find((v) => v.value === model)?.hint }}</p>
  </fieldset>
</template>

<style scoped>
.vis-group { border: 0; padding: 0; margin: 0; display: grid; gap: 8px; }
.vis-group legend { font: 600 16px/1.3 var(--f-ui); margin-bottom: 8px; padding: 0; }
.vis-options { display: grid; grid-template-columns: repeat(3, minmax(90px, 1fr)); gap: 6px; max-width: 420px; }
.vis-option {
  min-height: 44px; border: 1.5px solid var(--line); border-radius: var(--r-btn); background: transparent;
  color: var(--ink); font: 600 14px/1 var(--f-ui); cursor: pointer;
}
.vis-option[aria-checked='true'] { background: var(--accent); color: var(--on-accent); border-color: var(--accent); }
.vis-option:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.small { font-size: 14px; margin: 0; }
</style>
