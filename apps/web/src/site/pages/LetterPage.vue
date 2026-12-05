<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { toUserError, type UserFacingError } from '@shared/api/client'
import FamilyPill from '@shared/components/FamilyPill.vue'
import HallmarkSeal from '@shared/components/HallmarkSeal.vue'
import { renderLetter } from '@shared/letters/renderLetter'
import type { SiteLetter, SiteMedia } from '@shared/site/types'
import { useTerms } from '@shared/terms/useTerms'
import { source } from '../data/siteData'
import { duration, longDate, mediaCounts, shortDate } from '../format'

const props = defineProps<{ week: string }>()
const { t } = useTerms()

const letter = ref<SiteLetter | null>(null)
const error = ref<UserFacingError | null>(null)

watch(() => props.week, async (key) => {
  letter.value = null
  error.value = null
  try {
    letter.value = await source.value.letter(key)
    window.scrollTo({ top: 0 })
  } catch (e) {
    error.value = toUserError(e)
  }
}, { immediate: true })

const byId = computed(() => new Map((letter.value?.media ?? []).map((m) => [m.id, m])))
// Safe for v-html: raw HTML is off and only this edition's library photos are rendered.
const bodyHtml = computed(() => letter.value
  ? renderLetter(letter.value.bodyMarkdown, {
      mediaUrl: (id) => (byId.value.has(id) ? source.value.mediaUrl(id, 'web') : null),
      caption: (id) => byId.value.get(id)?.caption ?? null,
    })
  : '')
const voiceNotes = computed(() => letter.value?.media.filter((m) => m.kind === 'Audio') ?? [])
const gallery = computed(() => letter.value?.media.filter((m) => m.kind !== 'Audio') ?? [])
const companions = computed(() => letter.value?.chapter?.people.map((p) => p.name).join(', ') ?? '')

function alt(m: SiteMedia) {
  return m.caption ?? ''
}
</script>

<template>
  <div v-if="error" class="card" role="alert">
    <strong>{{ error.whatHappened }}</strong> {{ error.whatToDo }}
    <p><RouterLink to="/timeline">Back to the timeline</RouterLink></p>
  </div>
  <p v-else-if="!letter" class="secondary">Loading…</p>

  <article v-else class="letter">
    <nav class="crumbs" aria-label="Breadcrumb">
      <RouterLink to="/letters">{{ t('entries', { capitalize: true }) }}</RouterLink>
      <template v-if="letter.chapter"> / <span>{{ letter.chapter.name }}</span></template>
      / <span aria-current="page">Week {{ letter.summary.week }}</span>
    </nav>

    <header class="head">
      <p class="eyebrow">{{ t('entry') }} · {{ t('entryDay') }}, {{ longDate(letter.summary.pDayDate) }} · Week {{ letter.summary.week }}</p>
      <h1>{{ letter.summary.title }}</h1>
      <p class="secondary meta">
        <template v-if="letter.chapter">{{ letter.chapter.name }}</template>
        <template v-if="letter.area">
          · <RouterLink :to="{ path: '/map', query: { area: letter.area.id } }" class="area-link">{{ letter.area.name }} · see on the map</RouterLink>
        </template>
        <template v-if="companions"> · with {{ companions }}</template>
        · {{ letter.summary.readMinutes }} min read
      </p>
      <p v-if="letter.hallmarks.length" class="includes">
        <HallmarkSeal :size="22" />
        Includes a {{ t('hallmark') }}: {{ letter.hallmarks.map((h) => h.label.toLowerCase()).join(', ') }}
      </p>
    </header>

    <!-- eslint-disable-next-line vue/no-v-html -->
    <div class="letter-body" v-html="bodyHtml" />

    <section v-for="h in letter.hallmarks" :key="h.id" class="card hallmark" :aria-label="`${t('hallmark', { capitalize: true })}: ${h.title}`">
      <div class="hm-head">
        <HallmarkSeal :size="34" />
        <span class="eyebrow">{{ h.starred ? '★ ' : '' }}{{ t('hallmark') }} · {{ longDate(h.date) }}</span>
        <FamilyPill v-if="h.visibility === 'Family'" />
      </div>
      <h2>{{ h.title }}</h2>
      <div v-if="h.media.length" class="strip">
        <img v-for="m in h.media.slice(0, 3)" :key="m.id" :src="source.mediaUrl(m.id, 'thumb')" :alt="alt(m)" loading="lazy" />
        <span v-if="h.media.length > 3" class="more">+{{ h.media.length - 3 }}</span>
      </div>
      <p v-if="h.description" class="desc">{{ h.description }}</p>
    </section>

    <section v-for="v in voiceNotes" :key="v.id" class="card voice" :aria-label="v.caption ?? 'Voice note'">
      <strong>{{ v.caption ?? 'Voice note' }}</strong>
      <span v-if="v.durationMs" class="secondary">{{ duration(v.durationMs) }}</span>
      <audio controls preload="none" :src="source.mediaUrl(v.id, 'original')" />
    </section>

    <section v-if="gallery.length" class="gallery" aria-labelledby="gallery-h">
      <h2 id="gallery-h">All {{ mediaCounts(letter.summary.photos, letter.summary.videos) || 'photos' }} from this week</h2>
      <ul>
        <li v-for="m in gallery" :key="m.id">
          <a :href="source.mediaUrl(m.id, 'web')" target="_blank" rel="noopener">
            <img :src="source.mediaUrl(m.id, 'thumb')" :alt="alt(m) || `Photo ${gallery.indexOf(m) + 1}`" loading="lazy" />
          </a>
        </li>
      </ul>
    </section>

    <nav class="prevnext" aria-label="More letters">
      <RouterLink v-if="letter.previous" :to="`/letter/${letter.previous.key}`" class="card pn prev">
        <span class="secondary">← Week {{ letter.previous.week }} · {{ shortDate(letter.previous.pDayDate) }}</span>
        <strong>{{ letter.previous.title }}</strong>
      </RouterLink>
      <span v-else />
      <RouterLink v-if="letter.next" :to="`/letter/${letter.next.key}`" class="card pn next">
        <span class="secondary">Week {{ letter.next.week }} · {{ shortDate(letter.next.pDayDate) }} →</span>
        <strong>{{ letter.next.title }}</strong>
      </RouterLink>
      <div v-else-if="letter.nextExpected" class="card pn next upcoming">
        <span class="secondary">Week {{ letter.summary.week + 1 }} →</span>
        <strong>Arrives next {{ t('entryDay') }}, {{ shortDate(letter.nextExpected) }}</strong>
      </div>
    </nav>
  </article>
</template>

<style scoped>
.letter { display: grid; gap: 28px; max-width: 820px; margin: 0 auto; }
.crumbs { font: 500 14px/1.4 var(--f-ui); color: var(--ink-2); }
.head { display: grid; gap: 10px; }
.head h1 { font-size: calc(46px * var(--scale)); line-height: 1.08; }
.eyebrow { margin: 0; font: 700 12px/1.3 var(--f-ui); letter-spacing: .1em; text-transform: uppercase; color: var(--accent-text); }
.meta { margin: 0; }
.includes { display: inline-flex; align-items: center; gap: 8px; margin: 0; font: 600 15px/1.3 var(--f-ui); }
.hallmark { display: grid; gap: 12px; border-color: var(--star); box-shadow: 0 0 0 1.5px var(--star) inset; }
.hm-head { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
.hallmark h2 { font-size: calc(30px * var(--scale)); }
.desc { margin: 0; font: 400 18px/1.6 var(--f-body); }
.strip { display: flex; gap: 8px; flex-wrap: wrap; }
.strip img { width: 150px; height: 150px; object-fit: cover; border-radius: var(--r-photo); }
.more { display: grid; place-items: center; width: 150px; height: 150px; border-radius: var(--r-photo); background: var(--tint); color: var(--on-tint); font: 700 22px/1 var(--f-ui); }
.voice { display: grid; grid-template-columns: 1fr auto; gap: 8px 12px; align-items: center; }
.voice audio { grid-column: 1 / -1; width: 100%; }
.gallery h2 { font-size: calc(24px * var(--scale)); margin-bottom: 12px; }
.gallery ul { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(150px, 1fr)); gap: 8px; }
.gallery img { width: 100%; aspect-ratio: 1; object-fit: cover; display: block; border-radius: var(--r-photo); }
.gallery a:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; display: block; }
.prevnext { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; }
.pn { display: grid; gap: 4px; color: var(--ink); text-decoration: none; min-height: 44px; }
.pn strong { font: 400 calc(20px * var(--scale)) / 1.2 var(--f-display); }
.next { text-align: right; }
.upcoming { border-style: dashed; }
@media (max-width: 700px) { .prevnext { grid-template-columns: 1fr; } .strip img, .more { width: 100px; height: 100px; } }
</style>
