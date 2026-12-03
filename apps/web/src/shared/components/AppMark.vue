<script setup lang="ts">
// Footsteps wordmark glyph: three steps in the accent colour plus a gold hallmark star.
// The wordmark text comes from config (white-label), never hard-coded here.
defineProps<{ name: string; size?: number }>()
</script>

<template>
  <span class="mark">
    <svg :width="size ?? 32" :height="size ?? 32" viewBox="0 0 64 64" aria-hidden="true">
      <circle cx="13" cy="50" r="5" fill="currentColor" />
      <circle cx="27" cy="41" r="6" fill="currentColor" />
      <circle cx="43" cy="30" r="7" fill="currentColor" />
      <g transform="translate(51 14) scale(1.5)">
        <path
          d="M0-7L2.1-2.6 6.7-2.2 3.4 1.2 4.3 5.7 0 3.4-4.3 5.7-3.4 1.2-6.7-2.2-2.1-2.6Z"
          class="star"
        />
      </g>
    </svg>
    <span class="word">{{ name }}</span>
  </span>
</template>

<style scoped>
.mark { display: inline-flex; align-items: center; gap: 10px; color: var(--accent); }
.word { font: 400 calc(24px * var(--scale)) / 1 var(--f-display); color: var(--ink); }
.star { fill: var(--star); stroke: var(--star-ink); stroke-width: .8; }
:global([data-theme='starlight']) .star { stroke: none; }
</style>
