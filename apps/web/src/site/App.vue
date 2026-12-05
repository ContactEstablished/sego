<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import FamilyPill from '@shared/components/FamilyPill.vue'
import { appConfig } from '@shared/appConfig'
import { useTerms } from '@shared/terms/useTerms'
import type { SiteJourney } from '@shared/site/types'
import { edition, exported, isPreview, setEdition, source, useJourneyTemplate } from './data/siteData'

const { t } = useTerms()
const journey = ref<SiteJourney | null>(null)

async function loadJourney() {
  try {
    const timeline = await source.value.timeline()
    journey.value = timeline.journey
    await useJourneyTemplate(timeline.journey.templateKey)
  } catch {
    journey.value = null // pages show their own error
  }
}
onMounted(loadJourney)
watch(source, loadJourney)

const siteName = computed(() => {
  const j = journey.value
  if (!j) return appConfig.appName
  return j.siteTitle ?? [j.personTitle, j.personName].filter(Boolean).join(' ')
})
const subtitle = computed(() => journey.value?.journeyName ?? '')
const updated = exported
  ? new Date(exported.builtAtUtc).toLocaleDateString(undefined, { weekday: 'long', month: 'short', day: 'numeric', year: 'numeric' })
  : null

const nav = computed(() => [
  { to: '/', label: 'This week' },
  { to: '/map', label: 'Map' },
  { to: '/timeline', label: 'Timeline' },
  { to: '/letters', label: t('entries', { capitalize: true }) },
  { to: '/highlights', label: 'Highlights' },
])
</script>

<template>
  <div class="site">
    <div v-if="isPreview" class="preview-bar" role="region" aria-label="Preview">
      <span>Preview of the site</span>
      <div role="radiogroup" aria-label="Edition" class="editions">
        <button type="button" role="radio" :aria-checked="edition === 'Family'" @click="setEdition('Family')">Family edition</button>
        <button type="button" role="radio" :aria-checked="edition === 'Public'" @click="setEdition('Public')">Public edition</button>
      </div>
      <a href="/studio.html" class="back">Back to the studio</a>
    </div>
    <header class="top">
      <span class="brand">
        <span class="name">{{ siteName }}</span>
        <span v-if="subtitle" class="sub">{{ subtitle }}</span>
      </span>
      <nav aria-label="Site" class="desk-nav">
        <RouterLink v-for="n in nav" :key="n.to" :to="n.to" class="tab">{{ n.label }}</RouterLink>
      </nav>
      <span class="pill-slot"><FamilyPill v-if="edition === 'Family'" /></span>
    </header>
    <main class="page"><RouterView :key="edition" /></main>
    <footer class="foot">
      <span>Places are shown to about 1 km. Homes and the apartment are never pinned.</span>
      <span v-if="updated">Updated {{ updated }}</span>
    </footer>
    <nav aria-label="Site" class="tabbar">
      <RouterLink v-for="n in nav.filter((x) => x.to !== '/letters')" :key="n.to" :to="n.to" class="tab">{{ n.label }}</RouterLink>
    </nav>
  </div>
</template>

<style scoped>
.preview-bar {
  display: flex; align-items: center; justify-content: center; gap: 16px; flex-wrap: wrap;
  padding: 6px 16px; background: var(--ink); color: var(--page); font: 600 14px/1.2 var(--f-ui);
}
.editions { display: flex; gap: 4px; }
.editions button {
  min-height: 36px; padding: 0 12px; border-radius: 8px; border: 1px solid color-mix(in srgb, var(--page) 40%, transparent);
  background: transparent; color: var(--page); font: 600 14px/1 var(--f-ui); cursor: pointer;
}
.editions button[aria-checked='true'] { background: var(--page); color: var(--ink); }
.back { color: var(--page); }
.top {
  display: grid; grid-template-columns: 1fr auto 1fr; align-items: center;
  padding: 18px 56px; border-bottom: 1px solid var(--line);
}
.brand { display: grid; gap: 2px; }
.name { font: 600 18px/1.2 var(--f-ui); }
.sub { font: 500 14px/1.2 var(--f-ui); color: var(--ink-2); }
.pill-slot { justify-self: end; }
.desk-nav { display: flex; gap: 4px; }
.tab {
  display: inline-flex; align-items: center; justify-content: center; min-height: 44px; padding: 0 18px;
  border-radius: 10px; color: var(--ink-2); text-decoration: none; font: 600 15px/1 var(--f-ui);
}
.tab.router-link-exact-active { background: var(--tint); color: var(--on-tint); }
.page { max-width: 1216px; margin: 0 auto; padding: 40px 56px 120px; }
.tabbar { display: none; }
.foot {
  max-width: 1216px; margin: 0 auto; padding: 24px 56px 40px; border-top: 1px solid var(--line);
  display: flex; flex-wrap: wrap; justify-content: space-between; gap: 8px 24px; font: 500 14px/1.5 var(--f-ui); color: var(--ink-2);
}

@media (max-width: 900px) {
  .top { grid-template-columns: 1fr auto; padding: 14px 18px; }
  .desk-nav { display: none; }
  .page { padding: 24px 18px 40px; }
  .foot { padding: 20px 18px 110px; }
  .tabbar {
    display: grid; grid-template-columns: repeat(4, 1fr); gap: 4px;
    position: fixed; inset: auto 0 0 0; padding: 8px 10px calc(8px + env(safe-area-inset-bottom));
    background: var(--card); border-top: 1px solid var(--line);
  }
  .tabbar .tab { min-height: 50px; padding: 0 6px; }
}
</style>
