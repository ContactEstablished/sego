<script setup lang="ts">
import { computed } from 'vue'
import { useRoute } from 'vue-router'
import AppMark from '@shared/components/AppMark.vue'
import { appConfig } from '@shared/appConfig'
import { useTerms } from '@shared/terms/useTerms'
import { useLibraryStore } from './libraryStore'

const route = useRoute()
const library = useLibraryStore()
const { t } = useTerms()

const nav = computed(() => [
  { to: '/inbox', label: 'Inbox' },
  { to: '/letters', label: t('entries', { capitalize: true }) },
  { to: '/hallmarks', label: t('hallmarks', { capitalize: true }) },
  { to: '/areas', label: `${t('places', { capitalize: true })} & ${t('chapters')}` },
  { to: '/people', label: 'People & privacy' },
  { to: '/export', label: 'Export' },
  { to: '/settings', label: 'Settings' },
])

const journeyLine = computed(() => {
  const j = library.status?.journey
  return j ? [j.personTitle, j.personName].filter(Boolean).join(' ') : ''
})
</script>

<template>
  <RouterView v-if="route.meta.bare" />
  <div v-else class="studio">
    <aside class="rail">
      <AppMark :name="appConfig.appName" />
      <p v-if="journeyLine" class="secondary who">{{ journeyLine }}</p>
      <nav aria-label="Studio">
        <RouterLink v-for="item in nav" :key="item.to" :to="item.to" class="nav-link">{{ item.label }}</RouterLink>
      </nav>
    </aside>
    <main class="content">
      <RouterView />
    </main>
  </div>
</template>

<style scoped>
.studio { display: grid; grid-template-columns: 280px 1fr; min-height: 100vh; }
.rail {
  background: var(--card); border-right: 1px solid var(--line);
  padding: 28px 18px; display: flex; flex-direction: column; gap: 18px;
}
.who { margin: 0; }
nav { display: grid; gap: 4px; }
.nav-link {
  display: flex; align-items: center; min-height: 44px; padding: 0 14px;
  border-radius: 10px; color: var(--ink-2); text-decoration: none;
  font: 600 16px/1 var(--f-ui);
}
.nav-link:hover { color: var(--ink); }
.nav-link.router-link-active { background: var(--tint); color: var(--on-tint); }
.content { padding: 48px 56px; }
</style>
