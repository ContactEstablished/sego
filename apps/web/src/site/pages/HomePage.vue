<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { toUserError, type UserFacingError } from '@shared/api/client'
import FamilyPill from '@shared/components/FamilyPill.vue'
import HallmarkSeal from '@shared/components/HallmarkSeal.vue'
import type { SiteHallmark, SiteHome, SiteMedia } from '@shared/site/types'
import { useTerms } from '@shared/terms/useTerms'
import { useTheme } from '@shared/theme/useTheme'
import { source } from '../data/siteData'
import { dateRange, longDate, shortDate } from '../format'
import { localTime, progressWords, statsSentence } from '../home/homeModel'
import ProgressStrip from '../home/ProgressStrip.vue'

const { t } = useTerms()
const { theme } = useTheme()

const home = ref<SiteHome | null>(null)
const error = ref<UserFacingError | null>(null)
const clock = ref(new Date())
let timer: ReturnType<typeof setInterval> | undefined

onMounted(async () => {
  timer = setInterval(() => { clock.value = new Date() }, 30_000)
  try {
    home.value = await source.value.home()
  } catch (e) {
    error.value = toUserError(e)
  }
})
onBeforeUnmount(() => clearInterval(timer))

const j = computed(() => home.value?.journey ?? null)
const name = computed(() => (j.value ? [j.value.personTitle, j.value.personName].filter(Boolean).join(' ') : ''))
const latest = computed(() => home.value?.latest ?? null)
const p = computed(() => home.value?.progress ?? null)

function monthYear(iso: string): string {
  return new Date(`${iso}T00:00:00`).toLocaleDateString(undefined, { month: 'short', year: 'numeric' })
}

const eyebrow = computed(() => {
  const l = latest.value
  const pr = p.value
  if (!l || !pr) return ''
  const month = pr.monthsTotal ? ` · Month ${Math.min(pr.monthsIn + 1, pr.monthsTotal)} of ${pr.monthsTotal}` : ''
  return `Week ${l.summary.week}${month}`
})
const letterMeta = computed(() => {
  const l = latest.value
  if (!l) return ''
  return [`${t('entryDay')} ${t('entry')}`, longDate(l.summary.pDayDate), l.area?.name ?? l.chapterName].filter(Boolean).join(' · ')
})

const now = computed(() => home.value?.now ?? null)
const companions = computed(() =>
  (now.value?.chapter.people ?? []).filter((x) => x.role !== 'Leader' && x.role !== 'Other').map((x) => x.name))
const nowPlace = computed(() => now.value?.area?.name ?? now.value?.chapter.placeName ?? now.value?.chapter.name ?? '')
const nowWhere = computed(() => {
  if (!now.value?.area || !j.value?.mainCity) return ''
  return `${/^[aeiou]/i.test(t('place')) ? 'an' : 'a'} ${t('place')} of ${j.value.mainCity}`
})
const time = computed(() => (j.value ? localTime(j.value.timeZoneId, clock.value) : ''))

const progressTitle = computed(() => (p.value ? progressWords(p.value, longDate) : ''))
const stats = computed(() => home.value
  ? statsSentence(home.value.stats, {
    entry: t('entry'), entries: t('entries'), place: t('place'), places: t('places'), companion: t('companion'), hallmark: t('hallmark'),
  })
  : '')
const stripSummary = computed(() => {
  const pr = p.value
  if (!pr) return ''
  const current = pr.chapters.find((c) => c.state === 'Current')
  return [progressTitle.value, current ? `now in ${current.name}` : '', stats.value].filter(Boolean).join('. ')
})

function hallmarkLink(h: SiteHallmark): string {
  return h.letterKey ? `/letter/${h.letterKey}` : '/timeline?show=hallmarks'
}
function alt(m: SiteMedia): string {
  return m.caption ?? (m.takenAtLocal ? `Photo from ${shortDate(m.takenAtLocal)}` : 'Photo')
}
function tilt(i: number): string {
  return `rotate(calc(var(--tilt) * ${[-1.2, 0.9, -0.6, 1.4, -1, 0.7][i % 6]}deg))`
}
</script>

<template>
  <div class="home" :class="theme">
    <div v-if="error" class="card problem" role="alert">
      <strong>{{ error.whatHappened }}</strong> {{ error.whatToDo }}
    </div>
    <p v-else-if="!home" class="secondary">Loading…</p>

    <template v-else>
      <!-- Hero: the one place (with the progress strip) the themes lay out differently. -->
      <section v-if="theme === 'starlight' && home.heroPhoto" class="hero-night">
        <img :src="source.mediaUrl(home.heroPhoto.id, 'web')" :alt="alt(home.heroPhoto)" />
        <div class="scrim">
          <p class="eyebrow">{{ eyebrow || name }}</p>
          <h1>{{ latest?.summary.title ?? name }}</h1>
          <p v-if="latest" class="meta">{{ letterMeta }}</p>
          <div class="hero-actions">
            <RouterLink v-if="latest" class="btn btn-primary" :to="`/letter/${latest.summary.key}`">Read this week’s {{ t('entry') }}</RouterLink>
            <RouterLink class="btn btn-secondary on-dark" to="/map">See the {{ t('places') }}</RouterLink>
          </div>
        </div>
      </section>

      <section v-else class="hero-day">
        <div v-if="home.heroPhoto" class="prints">
          <figure class="print hero-print">
            <img :src="source.mediaUrl(home.heroPhoto.id, 'web')" :alt="alt(home.heroPhoto)" />
            <figcaption v-if="home.heroPhoto.caption">{{ home.heroPhoto.caption }}</figcaption>
          </figure>
        </div>
        <div class="hero-text">
          <p class="eyebrow">{{ eyebrow || j?.journeyName }}</p>
          <h1>{{ latest?.summary.title ?? name }}</h1>
          <p v-if="latest" class="meta">{{ letterMeta }}</p>
          <p v-else-if="home.today < home.progress.startDate" class="meta">
            The {{ t('journey') }} starts {{ longDate(home.progress.startDate) }}. The first {{ t('entry') }} will be here soon after.
          </p>
          <p v-else class="meta">The first {{ t('entry') }} will be here after the first {{ t('entryDay') }}.</p>

          <article v-if="latest" class="card teaser">
            <p v-if="latest.greeting" class="greeting">{{ latest.greeting }}</p>
            <p class="teaser-text">{{ latest.teaser }}</p>
            <RouterLink class="btn btn-primary" :to="`/letter/${latest.summary.key}`">Keep reading the {{ t('entry') }}</RouterLink>
          </article>
        </div>
      </section>

      <article v-if="theme === 'starlight' && latest" class="card teaser">
        <p v-if="latest.greeting" class="greeting">{{ latest.greeting }}</p>
        <p class="teaser-text">{{ latest.teaser }}</p>
        <RouterLink class="btn btn-primary" :to="`/letter/${latest.summary.key}`">Keep reading the {{ t('entry') }}</RouterLink>
      </article>

      <div class="now-and-progress">
        <section v-if="now" class="card now" aria-labelledby="now-title">
          <div class="now-head">
            <div>
              <h2 id="now-title" class="eyebrow">Right now</h2>
              <p class="place">{{ nowPlace }}</p>
              <p v-if="nowWhere" class="secondary">{{ nowWhere }}</p>
            </div>
            <span v-if="theme === 'keepsake'" class="postmark" aria-hidden="true">Week<br /><strong>{{ now.week }}</strong></span>
            <span v-else class="big-week" aria-hidden="true">{{ now.week }}</span>
          </div>
          <dl class="rows">
            <div v-if="companions.length">
              <dt>{{ t('companion', { capitalize: true }) }}</dt>
              <dd>{{ companions.join(', ') }}</dd>
            </div>
            <div>
              <dt>{{ t('chapter', { capitalize: true }) }}</dt>
              <dd>{{ now.chapter.name }} · {{ dateRange(now.chapter.startDate, now.chapter.endDate) }}</dd>
            </div>
            <div v-if="now.nextEntryDay">
              <dt>Next {{ t('entryDay') }}</dt>
              <dd>{{ longDate(now.nextEntryDay) }}</dd>
            </div>
            <div>
              <dt>Local time there</dt>
              <dd>{{ time }}</dd>
            </div>
          </dl>
          <p class="sr-only">Week {{ now.week }}</p>
        </section>

        <section v-if="home.progress.chapters.length" class="card progress" aria-labelledby="progress-title">
          <h2 id="progress-title">{{ progressTitle }}</h2>
          <ProgressStrip :progress="home.progress" :summary="stripSummary" />
          <div class="strip-labels">
            <span>Started {{ shortDate(home.progress.startDate) }}</span>
            <span v-if="now" class="today-label">Today · week {{ now.week }}</span>
            <span v-if="home.progress.halfway">Halfway · {{ monthYear(home.progress.halfway) }}</span>
            <span v-if="home.progress.endDate">{{ t('homecoming', { capitalize: true }) }} · ~{{ monthYear(home.progress.endDate) }}</span>
          </div>
          <p v-if="stats" class="stats">{{ stats }}</p>
        </section>
      </div>

      <section v-if="home.hallmarks.length" class="block" aria-labelledby="hallmarks-title">
        <div class="block-head">
          <h2 id="hallmarks-title">{{ t('hallmark', { capitalize: true }) }} moments</h2>
          <RouterLink to="/highlights">Play all</RouterLink>
        </div>
        <ul class="moments">
          <li v-for="(h, i) in home.hallmarks" :key="h.id + h.date">
            <RouterLink :to="hallmarkLink(h)" class="moment">
              <span class="print moment-print" :style="{ transform: tilt(i) }">
                <img v-if="h.media[0]" :src="source.mediaUrl(h.media[0].id, 'thumb')" alt="" loading="lazy" />
                <span v-else class="no-photo" />
                <HallmarkSeal v-if="h.starred" class="moment-seal" :size="30" label="Starred" />
                <FamilyPill v-if="h.visibility === 'Family'" class="moment-pill" short />
              </span>
              <strong>{{ h.title }}</strong>
              <span class="secondary">{{ shortDate(h.date) }} · {{ h.label }}</span>
            </RouterLink>
          </li>
        </ul>
      </section>

      <section v-if="home.photos.length" class="block" aria-labelledby="photos-title">
        <div class="block-head">
          <h2 id="photos-title">This week’s photos</h2>
          <RouterLink to="/timeline">Everything, week by week</RouterLink>
        </div>
        <p v-if="home.photosFrom && home.photosTo" class="secondary">{{ dateRange(home.photosFrom, home.photosTo) }}</p>
        <ul class="photos">
          <li v-for="m in home.photos" :key="m.id">
            <a :href="source.mediaUrl(m.id, 'web')" target="_blank" rel="noopener">
              <img :src="source.mediaUrl(m.id, 'thumb')" :alt="alt(m)" loading="lazy" />
            </a>
          </li>
        </ul>
      </section>
    </template>
  </div>
</template>

<style scoped>
.home { display: grid; gap: 48px; }
.problem { border-color: var(--accent); }
.eyebrow { margin: 0; }
h2.eyebrow { font: 700 15px/1.2 var(--f-ui); letter-spacing: .07em; text-transform: uppercase; color: var(--accent-text); }
h1 { margin: 0; font: 400 calc(58px * var(--scale)) / 1.08 var(--f-display); text-wrap: balance; }
h2 { margin: 0; font: 400 calc(34px * var(--scale)) / 1.12 var(--f-display); }
.meta { margin: 0; font: 500 16px/1.4 var(--f-ui); color: var(--ink-2); }

/* Keepsake hero: print on the left, words and the teaser on the right. */
.hero-day { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1.1fr); gap: 72px; align-items: center; }
.hero-day:not(:has(.prints)) { grid-template-columns: 1fr; }
.hero-text { display: grid; gap: 16px; align-content: center; }
.print { display: block; margin: 0; padding: var(--print-pad); background: var(--print-bg); box-shadow: var(--print-shadow); }
.print img { display: block; width: 100%; height: 100%; object-fit: cover; border-radius: var(--r-photo); }
.hero-print { transform: rotate(calc(var(--tilt) * -2.2deg)); }
.hero-print img { aspect-ratio: 4 / 3; height: auto; }
.hero-print figcaption { padding: 10px 4px 2px; font: var(--caption-style, normal) 400 16px/1.4 var(--f-body); color: var(--caption-ink, var(--ink-2)); }

/* Starlight hero: full-bleed photo with the words over a scrim. */
.hero-night { position: relative; width: 100vw; margin: -40px calc(50% - 50vw) 0; height: min(620px, 70vh); overflow: hidden; }
.hero-night img { width: 100%; height: 100%; object-fit: cover; display: block; }
.scrim {
  position: absolute; inset: 0; display: grid; align-content: end; gap: 14px; padding: 56px max(56px, calc(50vw - 552px));
  background: linear-gradient(90deg, rgba(8, 12, 22, .82) 0%, rgba(8, 12, 22, .35) 60%, transparent 100%);
  color: #F4EFE4;
}
.scrim .eyebrow { color: #F4A27A; }
.scrim h1 { font-size: calc(88px * var(--scale) * .8); line-height: .96; max-width: 16ch; }
.scrim .meta { color: #D6D9E0; }
.hero-actions { display: flex; gap: 12px; flex-wrap: wrap; }
.on-dark { color: #F4EFE4; border-color: #F4EFE4; }

.teaser { display: grid; gap: 12px; justify-items: start; }
.greeting { margin: 0; font: 400 calc(28px * var(--scale)) / 1.2 var(--f-display); }
.teaser-text { margin: 0; font: 400 18px/1.6 var(--f-body); display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; overflow: hidden; }

.now-and-progress { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1.5fr); gap: 24px; align-items: start; }
.now-and-progress > :only-child { grid-column: 1 / -1; }
.now { display: grid; gap: 16px; }
.now-head { display: flex; justify-content: space-between; gap: 12px; align-items: start; }
.now-head p { margin: 0; }
.place { font: 400 calc(34px * var(--scale)) / 1.1 var(--f-display); }
.postmark {
  flex: none; width: 84px; height: 84px; border-radius: 50%; border: 2px dashed var(--accent-text); color: var(--accent-text);
  display: grid; place-content: center; text-align: center; font: 700 14px/1.1 var(--f-ui); text-transform: uppercase;
  transform: rotate(calc(var(--tilt) * 8deg));
}
.postmark strong { font: 400 28px/1 var(--f-display); }
.big-week { font: 400 calc(64px * var(--scale)) / .9 var(--f-display); color: var(--accent-text); }
.rows { margin: 0; display: grid; }
.rows div { display: flex; justify-content: space-between; gap: 16px; padding: 10px 0; border-top: 1px solid var(--line); }
.rows dt { font: 500 15px/1.4 var(--f-ui); color: var(--ink-2); }
.rows dd { margin: 0; font: 600 16px/1.4 var(--f-ui); text-align: right; }
.progress { display: grid; gap: 18px; }
.strip-labels { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 6px 16px; font: 500 14px/1.3 var(--f-ui); color: var(--ink-2); }
.today-label { color: var(--ink); font-weight: 700; }
.stats { margin: 0; font: 400 17px/1.55 var(--f-body); }

.block { display: grid; gap: 16px; }
.block-head { display: flex; justify-content: space-between; align-items: baseline; gap: 12px; flex-wrap: wrap; }
.block-head a { font: 600 16px/1.3 var(--f-ui); color: var(--accent-text); }
.moments { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 24px 18px; }
.moment { display: grid; gap: 8px; color: var(--ink); text-decoration: none; font: 500 15px/1.35 var(--f-ui); }
.moment:focus-visible { outline: 3px solid var(--accent); outline-offset: 4px; border-radius: var(--r-card); }
.moment-print { position: relative; aspect-ratio: 1; }
.moment-print img { aspect-ratio: 1; }
.no-photo { display: block; width: 100%; height: 100%; border-radius: var(--r-photo); background: var(--tint); }
.moment-seal { position: absolute; top: 10px; left: 10px; }
.moment-pill { position: absolute; top: 10px; right: 10px; }
.moment strong { font: 600 16px/1.3 var(--f-ui); }
.photos { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 10px; }
.photos a { display: block; border-radius: var(--r-photo); overflow: hidden; }
.photos a:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.photos img { display: block; width: 100%; aspect-ratio: 1; object-fit: cover; }

@media (max-width: 900px) {
  .home { gap: 32px; }
  h1 { font-size: calc(35px * var(--scale)); line-height: 1.12; }
  h2 { font-size: calc(27px * var(--scale)); }
  .hero-day, .now-and-progress { grid-template-columns: 1fr; gap: 24px; }
  .hero-night { margin-top: -24px; height: 520px; }
  .scrim { padding: 24px 18px; background: linear-gradient(0deg, rgba(8, 12, 22, .9) 0%, rgba(8, 12, 22, .6) 60%, rgba(8, 12, 22, .15) 100%); }
  .scrim h1 { font-size: calc(46px * var(--scale)); line-height: 1; }
  .moments { display: flex; overflow-x: auto; padding: 6px 4px 12px; scroll-snap-type: x mandatory; }
  .moments li { flex: none; width: 204px; scroll-snap-align: start; }
  .photos { grid-template-columns: repeat(2, minmax(0, 1fr)); }
}
</style>
