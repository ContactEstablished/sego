<script setup lang="ts">
// Privacy cue: words plus an icon, never colour alone.
withDefaults(defineProps<{ short?: boolean }>(), { short: false })
</script>

<template>
  <span class="pill" :class="{ short }">
    <svg width="14" height="14" viewBox="0 0 16 16" aria-hidden="true">
      <rect x="3" y="7" width="10" height="8" rx="1.5" fill="currentColor" />
      <path d="M5 7V5a3 3 0 0 1 6 0v2" fill="none" stroke="currentColor" stroke-width="1.6" />
    </svg>
    {{ short ? 'Family' : 'Family only' }}
  </span>
</template>

<style scoped>
.pill {
  display: inline-flex; align-items: center; gap: 6px;
  min-height: 32px; padding: 0 12px; border-radius: 999px;
  background: var(--tint); color: var(--on-tint);
  font: 600 14px/1 var(--f-ui);
}
.pill.short { min-height: 0; padding: 4px 8px; background: var(--card); color: var(--ink); }
</style>
