<script setup lang="ts">
withDefaults(defineProps<{ size?: number; label?: string }>(), { size: 30, label: undefined })
</script>

<template>
  <svg :width="size" :height="size" viewBox="0 0 40 40" :role="label ? 'img' : undefined" :aria-label="label" :aria-hidden="label ? undefined : 'true'">
    <circle cx="20" cy="20" r="20" class="disc" />
    <path transform="translate(20 20.6) scale(1.95)" d="M0-7L2.1-2.6 6.7-2.2 3.4 1.2 4.3 5.7 0 3.4-4.3 5.7-3.4 1.2-6.7-2.2-2.1-2.6Z" class="glyph" />
  </svg>
</template>

<style scoped>
.disc { fill: var(--star); }
.glyph { fill: var(--star-ink); }
</style>
