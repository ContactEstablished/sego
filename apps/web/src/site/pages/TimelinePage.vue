<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { toUserError, type UserFacingError } from '@shared/api/client'
import FamilyPill from '@shared/components/FamilyPill.vue'
import HallmarkSeal from '@shared/components/HallmarkSeal.vue'
import type { SiteChapter, SiteHallmark, SiteLetterSummary, SitePhotoDay, SiteTimeline } from '@shared/site/types'
import { useTerms } from '@shared/terms/useTerms'
import { source } from '../data/siteData'
import { dateRange, mediaCounts, plural, shortDate, weekday } from '../format'

type Show = 'all' | 'letters' | 'hallmarks'
type Item =
  | { kind: 'letter'; date: string; letter: SiteLetterSummary }
  | { kind: 'hallmark'; date: string; hallmark: SiteHallmark }
  | { kind: 'photos'; date: string; day: SitePhotoDay }

const { t } = useTerms()
const route = useRoute()
const router = useRouter()

const data = ref<SiteTimeline | null>(null)
const error = ref<UserFacingError | null>(null)

const show = computed<Show>(() => (route.query.show === 'letters' || route.query.show === 'hallmarks' ? route.query.show : 'all'))
const filters = computed(() => [
  { key: 'all' as const, label: 'Everything', count: data.value ? data.value.letters.length + data.value.hallmarks.length + data.value.photoDays.length : 0 },
  { key: 'letters' as const, label: `${t('entries', { capitalize: true })} only`, count: data.value?.letters.length ?? 0 },
  { key: 'hallmarks' as const, label: `${t('hallmarks', { capitalize: true })} only`, count: data.value?.hallmarks.length ?? 0, star: true },
])

const groups = computed(() => {
  const d = data.value
  if (!d) return []
  const items: (Item & { chapterId: string | null })[] = []
  if (show.value !== 'hallmarks') for (const l of d.letters) items.push({ kind: 'letter', date: l.pDayDate, letter: l, chapterId: l.chapterId })
  if (show.value !== 'letters') for (const h of d.hallmarks) items.push({ kind: 'hallmark', date: h.date, hallmark: h, chapterId: h.chapterId })
  if (show.value === 'all') for (const p of d.photoDays) items.push({ kind: 'photos', date: p.date, day: p, chapterId: p.chapterId })
  const rank = { letter: 0, hallmark: 1, photos: 2 }
  items.sort((a, b) => b.date.localeCompare(a.date) || rank[a.kind] - rank[b.kind])

  const byChapter = new Map<string | null, Item[]>()
  for (const item of items) {
    const list = byChapter.get(item.chapterId) ?? []
    list.push(item)
    byChapter.set(item.chapterId, list)
  }
  const result: { chapter: SiteChapter | null; items: Item[] }[] = d.chapters
    .filter((c) => byChapter.has(c.id))
    .map((c) => ({ chapter: c, items: byChapter.get(c.id)! }))
  if (byChapter.has(null)) result.push({ chapter: null, items: byChapter.get(null)! })
  return result
})

function setShow(next: Show) {
  void router.replace({ query: next === 'all' ? {} : { show: next } })
}

function companions(c: SiteChapter): string {
  return c.people.length ? `with ${c.people.map((p) => p.name).join(', ')}` : ''
}

function jumpTo(id: string) {
  document.getElementById(`chapter-${id}`)?.scrollIntoView({ behavior: 'smooth', block: 'start' })
}

onMounted(async () => {
  try {
    data.value = await source.value.timeline()
  } catch (e) {
    error.value = toUserError(e)
  }
})
</script>

<template>
  <section class="timeline">
    <header class="head">
      <p class="eyebrow">Timeline by {{ t('chapter') }}</p>
      <h1>Timeline</h1>
      <div class="filters" role="group" aria-label="Show">
        <button v-for="f in filters" :key="f.key" type="button" class="filter" :aria-pressed="show === f.key" @click="setShow(f.key)">
          <span v-if="f.star" aria-hidden="true">★</span> {{ f.label }} <span class="count">{{ f.count }}</span>
        </button>
      </div>
    </header>

    <div v-if="error" class="card" role="alert"><strong>{{ error.whatHappened }}</strong> {{ error.whatToDo }}</div>
    <p v-else-if="!data" class="secondary">Loading…</p>
    <div v-else-if="groups.length === 0" class="card empty">
      <h2>Nothing here yet</h2>
      <p class="secondary">{{ t('entries', { capitalize: true }) }}, {{ t('hallmarks') }} and photos will show up here as they're added.</p>
    </div>

    <div v-else class="layout">
      <nav class="chapters" :aria-label="t('chapters', { capitalize: true })">
        <h2 class="side-title">{{ t('chapters', { capitalize: true }) }}</h2>
        <ol>
          <li v-for="g in groups" :key="g.chapter?.id ?? 'none'">
            <button type="button" class="chapter-link" @click="jumpTo(g.chapter?.id ?? 'none')">
              <strong>{{ g.chapter?.name ?? 'Other moments' }}</strong>
              <span v-if="g.chapter?.people.length" class="secondary small">{{ g.chapter.people.map((p) => p.name).join(', ') }}</span>
            </button>
          </li>
        </ol>
      </nav>

      <div class="groups">
        <section v-for="g in groups" :id="`chapter-${g.chapter?.id ?? 'none'}`" :key="g.chapter?.id ?? 'none'" class="group"
                 :aria-labelledby="`h-${g.chapter?.id ?? 'none'}`">
          <header class="group-head">
            <h2 :id="`h-${g.chapter?.id ?? 'none'}`">{{ g.chapter?.name ?? 'Other moments' }}</h2>
            <p v-if="g.chapter" class="secondary">
              {{ [companions(g.chapter), dateRange(g.chapter.startDate, g.chapter.endDate)].filter(Boolean).join(' · ') }}
            </p>
          </header>

          <ol class="items">
            <li v-for="item in g.items" :key="`${item.kind}-${item.date}-${item.kind === 'letter' ? item.letter.key : item.kind === 'hallmark' ? item.hallmark.id : 'p'}`" class="item">
              <div class="when">
                <span class="when-date">{{ shortDate(item.date) }}</span>
                <span class="when-day">{{ item.kind === 'letter' ? t('entryDay') : weekday(item.date) }}</span>
              </div>

              <RouterLink v-if="item.kind === 'letter'" :to="`/letter/${item.letter.key}`" class="card letter">
                <span class="eyebrow">{{ t('entry') }} · Week {{ item.letter.week }}</span>
                <strong class="title">{{ item.letter.title }}</strong>
                <span v-if="item.letter.excerpt" class="excerpt">{{ item.letter.excerpt }}</span>
                <span class="secondary small">
                  {{ [mediaCounts(item.letter.photos, item.letter.videos, item.letter.voiceNotes), `${item.letter.readMinutes} min read`].filter(Boolean).join(' · ') }}
                </span>
                <img v-if="item.letter.cover" class="cover" :src="source.mediaUrl(item.letter.cover.id, 'thumb')" alt="" loading="lazy" />
              </RouterLink>

              <article v-else-if="item.kind === 'hallmark'" class="card hallmark" :class="{ starred: item.hallmark.starred }">
                <div class="hm-head">
                  <HallmarkSeal :size="34" />
                  <span class="eyebrow">{{ item.hallmark.starred ? '★ ' : '' }}{{ t('hallmark') }} · {{ item.hallmark.label }}</span>
                  <FamilyPill v-if="item.hallmark.visibility === 'Family'" short />
                </div>
                <h3 class="title">{{ item.hallmark.title }}</h3>
                <div v-if="item.hallmark.media.length" class="strip">
                  <img v-for="m in item.hallmark.media.slice(0, 4)" :key="m.id" :src="source.mediaUrl(m.id, 'thumb')" :alt="m.caption ?? ''" loading="lazy" />
                  <span v-if="item.hallmark.media.length > 4" class="more">+{{ item.hallmark.media.length - 4 }}</span>
                </div>
                <p v-if="item.hallmark.description" class="desc">{{ item.hallmark.description }}</p>
                <p class="secondary small">
                  {{ mediaCounts(item.hallmark.photos, item.hallmark.videos) }}
                  <template v-if="item.hallmark.letterKey">
                    <template v-if="item.hallmark.photos || item.hallmark.videos"> · </template>
                    <RouterLink :to="`/letter/${item.hallmark.letterKey}`">in the Week {{ item.hallmark.letterKey.split('-')[0] }} {{ t('entry') }}</RouterLink>
                  </template>
                </p>
              </article>

              <div v-else class="photos">
                <strong>{{ item.day.title ?? plural(item.day.photos + item.day.videos, 'photo') }}</strong>
                <span v-if="item.day.title" class="secondary small"> · {{ mediaCounts(item.day.photos, item.day.videos) }}</span>
                <div class="strip">
                  <img v-for="m in item.day.media" :key="m.id" :src="source.mediaUrl(m.id, 'thumb')" :alt="m.caption ?? ''" loading="lazy" />
                </div>
              </div>
            </li>
          </ol>
        </section>
      </div>
    </div>
  </section>
</template>

<style scoped>
.timeline { display: grid; gap: 28px; }
.head { display: grid; gap: 10px; }
.head h1 { font-size: calc(44px * var(--scale)); }
.filters { display: flex; gap: 8px; flex-wrap: wrap; }
.filter {
  display: inline-flex; align-items: center; gap: 8px; min-height: 44px; padding: 0 16px; border-radius: 999px;
  border: 1.5px solid var(--ink); background: transparent; color: var(--ink); font: 600 15px/1 var(--f-ui); cursor: pointer;
}
.filter[aria-pressed='true'] { background: var(--ink); color: var(--page); }
.filter:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.count { opacity: .7; font-weight: 500; }
.layout { display: grid; grid-template-columns: 240px minmax(0, 1fr); gap: 40px; align-items: start; }
.chapters { position: sticky; top: 20px; }
.side-title { font: 600 14px/1.2 var(--f-ui); text-transform: uppercase; letter-spacing: .08em; color: var(--ink-2); margin-bottom: 10px; }
.chapters ol { list-style: none; margin: 0; padding: 0; display: grid; gap: 2px; }
.chapter-link {
  display: grid; gap: 2px; width: 100%; min-height: 44px; padding: 8px 12px; text-align: left; border: 0; border-radius: 10px;
  background: transparent; color: var(--ink); font: 600 15px/1.3 var(--f-ui); cursor: pointer;
}
.chapter-link:hover { background: var(--tint); }
.chapter-link:focus-visible { outline: 3px solid var(--accent); }
.groups { display: grid; gap: 48px; }
.group { scroll-margin-top: 20px; }
.group-head { border-bottom: 1px solid var(--line); padding-bottom: 10px; margin-bottom: 18px; }
.group-head h2 { font-size: calc(30px * var(--scale)); }
.group-head p { margin: 6px 0 0; }
.items { list-style: none; margin: 0; padding: 0; display: grid; gap: 18px; }
.item { display: grid; grid-template-columns: 88px minmax(0, 1fr); gap: 18px; align-items: start; }
.when { display: grid; gap: 2px; padding-top: 14px; }
.when-date { font: 600 16px/1.2 var(--f-ui); }
.when-day { font: 500 13px/1.2 var(--f-ui); color: var(--ink-2); }
.letter {
  display: grid; grid-template-columns: minmax(0, 1fr) auto; column-gap: 18px; row-gap: 6px; color: var(--ink); text-decoration: none;
}
.letter > :not(.cover) { grid-column: 1; }
.letter:hover { border-color: var(--ink-2); }
.letter:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.cover { grid-column: 2; grid-row: 1 / span 4; width: 120px; height: 120px; object-fit: cover; border-radius: var(--r-photo); }
.eyebrow { font: 700 12px/1.2 var(--f-ui); letter-spacing: .1em; text-transform: uppercase; color: var(--accent-text); }
.title { font: 400 calc(24px * var(--scale)) / 1.2 var(--f-display); margin: 0; }
.excerpt { font: 400 17px/1.55 var(--f-body); color: var(--ink-2); }
.small { font-size: 14px; }
.hallmark { display: grid; gap: 10px; border-color: var(--star); }
.hallmark.starred { box-shadow: 0 0 0 1.5px var(--star) inset; }
.hm-head { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
.desc { margin: 0; font: 400 17px/1.55 var(--f-body); }
.hallmark p { margin: 0; }
.strip { display: flex; gap: 6px; flex-wrap: wrap; align-items: center; }
.strip img { width: 96px; height: 96px; object-fit: cover; border-radius: var(--r-photo); background: var(--tint); }
.more { display: grid; place-items: center; width: 96px; height: 96px; border-radius: var(--r-photo); background: var(--tint); color: var(--on-tint); font: 700 18px/1 var(--f-ui); }
.photos { display: grid; gap: 8px; padding: 12px 0; }
.empty { display: grid; gap: 6px; }
@media (max-width: 900px) {
  .layout { grid-template-columns: 1fr; }
  .chapters { display: none; }
  .item { grid-template-columns: 1fr; gap: 6px; }
  .when { display: flex; gap: 8px; padding-top: 0; }
  .cover { width: 80px; height: 80px; }
}
</style>
