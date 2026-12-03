<script setup lang="ts">
// Phase 0 placeholder: shows where a screen will live and which phase builds it.
defineProps<{ eyebrow?: string; title: string; phase: number; summary: string }>()
</script>

<template>
  <section class="placeholder">
    <p v-if="eyebrow" class="eyebrow">{{ eyebrow }}</p>
    <h1>{{ title }}</h1>
    <div class="card">
      <p>{{ summary }}</p>
      <p class="secondary">This screen is coming in a later version (roadmap phase {{ phase }}).</p>
    </div>
    <slot />
  </section>
</template>

<style scoped>
.placeholder { display: grid; gap: 18px; max-width: 760px; }
.card p { margin: 0 0 8px; }
.card p:last-child { margin: 0; }
</style>
