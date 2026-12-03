<script setup lang="ts">
import { computed } from 'vue'
import FamilyPill from '@shared/components/FamilyPill.vue'
import { appConfig } from '@shared/appConfig'

// Phase 4 replaces this with data from the SiteDataSource (API preview or exported static data).
const nav = computed(() => [
  { to: '/', label: 'This week' },
  { to: '/map', label: 'Map' },
  { to: '/timeline', label: 'Timeline' },
  { to: '/highlights', label: 'Highlights' },
])
</script>

<template>
  <div class="site">
    <header class="top">
      <span class="name">{{ appConfig.appName }}</span>
      <nav aria-label="Site" class="desk-nav">
        <RouterLink v-for="n in nav" :key="n.to" :to="n.to" class="tab">{{ n.label }}</RouterLink>
      </nav>
      <span class="pill-slot"><FamilyPill /></span>
    </header>
    <main class="page"><RouterView /></main>
    <nav aria-label="Site" class="tabbar">
      <RouterLink v-for="n in nav" :key="n.to" :to="n.to" class="tab">{{ n.label }}</RouterLink>
    </nav>
  </div>
</template>

<style scoped>
.top {
  display: grid; grid-template-columns: 1fr auto 1fr; align-items: center;
  padding: 18px 56px; border-bottom: 1px solid var(--line);
}
.name { font: 600 18px/1.2 var(--f-ui); }
.pill-slot { justify-self: end; }
.desk-nav { display: flex; gap: 4px; }
.tab {
  display: inline-flex; align-items: center; justify-content: center; min-height: 44px; padding: 0 18px;
  border-radius: 10px; color: var(--ink-2); text-decoration: none; font: 600 15px/1 var(--f-ui);
}
.tab.router-link-exact-active { background: var(--tint); color: var(--on-tint); }
.page { max-width: 1216px; margin: 0 auto; padding: 40px 56px 120px; }
.tabbar { display: none; }

@media (max-width: 760px) {
  .top { grid-template-columns: 1fr auto; padding: 14px 18px; }
  .desk-nav { display: none; }
  .page { padding: 24px 18px 110px; }
  .tabbar {
    display: grid; grid-template-columns: repeat(4, 1fr); gap: 4px;
    position: fixed; inset: auto 0 0 0; padding: 8px 10px calc(8px + env(safe-area-inset-bottom));
    background: var(--card); border-top: 1px solid var(--line);
  }
  .tabbar .tab { min-height: 50px; padding: 0 6px; }
}
</style>
