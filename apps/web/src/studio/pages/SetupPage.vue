<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import AppMark from '@shared/components/AppMark.vue'
import FamilyPill from '@shared/components/FamilyPill.vue'
import { appConfig } from '@shared/appConfig'
import { api, toUserError, type UserFacingError } from '@shared/api/client'
import type { JourneyDetails } from '@shared/api/types'
import { isDesktop, pickFolder } from '@shared/composables/useDesktop'
import { useTerms, type JourneyTemplate } from '@shared/terms/useTerms'
import { useLibraryStore } from '../libraryStore'
import { suggestLibraryPath } from '../setup/suggestLibraryPath'
import MapDownloadPanel from '../components/MapDownloadPanel.vue'

const router = useRouter()
const library = useLibraryStore()
const { t, template, setTemplate } = useTerms()

const steps = computed(() => [
  { n: 1, label: `About the ${t('journey')}` },
  { n: 2, label: 'Library folder' },
  { n: 3, label: 'Offline map' },
  { n: 4, label: 'Photo sources' },
  { n: 5, label: 'Name and look' },
  { n: 6, label: 'Privacy' },
])
const step = ref(1)
const mapReady = ref(false)

const templates = ref<{ key: string; name: string }[]>([])
const timeZones = (() => {
  try { return Intl.supportedValuesOf('timeZone') } catch { return ['UTC'] }
})()

const form = reactive({
  templateKey: appConfig.defaultTemplate,
  personTitle: '',
  personName: '',
  journeyName: '',
  mainCity: '',
  homeCity: '',
  startDate: '',
  lengthMonths: null as number | null,
  chapterLengthWeeks: 6,
  timeZoneId: Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC',
})

const mode = ref<'create' | 'open'>('create')
const folder = ref('')
const folderTouched = ref(false)
const busy = ref(false)
const error = ref<UserFacingError | null>(null)
const step1Error = ref('')

onMounted(async () => {
  try {
    templates.value = await api.get('/api/templates')
    await loadTemplate(form.templateKey)
    if (!library.status) await library.refresh()
  } catch (e) {
    error.value = toUserError(e)
  }
})

async function loadTemplate(key: string) {
  const tpl = await api.get<JourneyTemplate>(`/api/templates/${encodeURIComponent(key)}`)
  setTemplate(tpl)
  form.lengthMonths = tpl.defaults.lengthMonths ?? tpl.lengthMonthsOptions[0] ?? null
  form.chapterLengthWeeks = tpl.defaults.chapterLengthWeeks
  if (form.personTitle && !tpl.personTitles.includes(form.personTitle)) form.personTitle = ''
}

watch(() => form.templateKey, (key) => { loadTemplate(key).catch((e) => (error.value = toUserError(e))) })

// Keep the suggested folder in sync with the name until the user edits it.
watch(
  () => [form.personName, form.journeyName, library.status?.suggestedParent] as const,
  ([person, journey, parent]) => {
    if (!folderTouched.value && parent) folder.value = suggestLibraryPath(parent, person, journey)
  },
  { immediate: true },
)

const previewName = computed(() => [form.personTitle, form.personName].filter(Boolean).join(' ') || 'Their name')

function validateStep1(): boolean {
  const missing: string[] = []
  if (!form.personName.trim()) missing.push('their name')
  if (!form.journeyName.trim()) missing.push(`the ${t('journey')} name`)
  if (!form.startDate) missing.push('the start date')
  step1Error.value = missing.length ? `Please fill in ${missing.join(', ')}.` : ''
  return missing.length === 0
}

function next() {
  if (step.value === 1 && !validateStep1()) return
  step.value++
}

async function browse() {
  const picked = await pickFolder(mode.value === 'create' ? 'Choose where to keep the library' : 'Choose your library folder')
  if (picked) {
    folderTouched.value = true
    folder.value = mode.value === 'create' ? suggestLibraryPath(picked, form.personName, form.journeyName) : picked
  }
}

async function submitLibrary() {
  error.value = null
  busy.value = true
  try {
    if (mode.value === 'create') {
      const journey: JourneyDetails = {
        templateKey: form.templateKey,
        personTitle: form.personTitle || null,
        personName: form.personName,
        journeyName: form.journeyName,
        mainCity: form.mainCity || null,
        homeCity: form.homeCity || null,
        startDate: form.startDate,
        lengthMonths: form.lengthMonths,
        chapterLengthWeeks: form.chapterLengthWeeks,
        timeZoneId: form.timeZoneId,
        siteTitle: null,
      }
      await api.post('/api/library/create', { path: folder.value, journey })
    } else {
      await api.post('/api/library/open', { path: folder.value })
    }
    await library.refresh()
    if (mode.value === 'open') {
      await router.push('/inbox')
    } else {
      step.value = 3
    }
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="setup">
    <aside class="rail">
      <AppMark :name="appConfig.appName" />
      <ol class="steps">
        <li v-for="s in steps" :key="s.n" :class="{ current: s.n === step, done: s.n < step }" :aria-current="s.n === step ? 'step' : undefined">
          <span class="num">{{ s.n }}</span>{{ s.label }}
        </li>
      </ol>
    </aside>

    <main class="form">
      <div v-if="error" class="alert" role="alert">
        <strong>{{ error.whatHappened }}</strong>
        <span>{{ error.whatToDo }}</span>
      </div>

      <!-- Step 1: journey details -->
      <form v-if="step === 1" class="step" novalidate @submit.prevent="next">
        <p class="eyebrow">Step 1 of 6</p>
        <h1>About the {{ t('journey') }}</h1>

        <div class="field">
          <label for="tpl">Kind of journey</label>
          <select id="tpl" v-model="form.templateKey" class="input">
            <option v-for="tp in templates" :key="tp.key" :value="tp.key">{{ tp.name }}</option>
          </select>
        </div>

        <div class="row">
          <div v-if="template.personTitles.length" class="field narrow">
            <label for="title">Title</label>
            <select id="title" v-model="form.personTitle" class="input">
              <option value="">None</option>
              <option v-for="pt in template.personTitles" :key="pt" :value="pt">{{ pt }}</option>
            </select>
          </div>
          <div class="field">
            <label for="name">Their name</label>
            <input id="name" v-model="form.personName" class="input" autocomplete="off" required />
          </div>
        </div>

        <div class="field">
          <label for="jname">{{ t('journey', { capitalize: true }) }} name</label>
          <input id="jname" v-model="form.journeyName" class="input" autocomplete="off" required />
        </div>

        <div class="row">
          <div class="field">
            <label for="city">Main city</label>
            <input id="city" v-model="form.mainCity" class="input" autocomplete="off" />
            <span class="hint">Used for the offline map.</span>
          </div>
          <div class="field">
            <label for="home">Home town</label>
            <input id="home" v-model="form.homeCity" class="input" autocomplete="off" />
          </div>
        </div>

        <div class="row">
          <div class="field">
            <label for="start">Start date</label>
            <input id="start" v-model="form.startDate" type="date" class="input" required />
          </div>
          <div v-if="template.lengthMonthsOptions.length" class="field">
            <label for="len">Length</label>
            <select id="len" v-model.number="form.lengthMonths" class="input">
              <option v-for="m in template.lengthMonthsOptions" :key="m" :value="m">{{ m }} months</option>
            </select>
          </div>
          <div class="field">
            <label for="chlen">{{ t('chapter', { capitalize: true }) }} length (weeks)</label>
            <input id="chlen" v-model.number="form.chapterLengthWeeks" type="number" min="1" max="52" class="input" />
          </div>
        </div>

        <div class="field">
          <label for="tz">Their local time zone</label>
          <select id="tz" v-model="form.timeZoneId" class="input">
            <option v-for="z in timeZones" :key="z" :value="z">{{ z.replaceAll('_', ' ') }}</option>
          </select>
          <span class="hint">Dates and "their local time" are shown in this time zone.</span>
        </div>

        <p v-if="step1Error" class="inline-error" role="alert">{{ step1Error }}</p>

        <div class="footer">
          <span />
          <button type="submit" class="btn btn-primary">Continue to library folder</button>
        </div>
      </form>

      <!-- Step 2: library folder -->
      <form v-else-if="step === 2" class="step" novalidate @submit.prevent="submitLibrary">
        <p class="eyebrow">Step 2 of 6</p>
        <h1>Where to keep everything</h1>
        <p class="secondary lead">
          Photos, {{ t('entries') }}, the map and the finished site all live in one folder on this computer.
          To move or back up the {{ t('journey') }}, copy the whole folder.
        </p>

        <fieldset class="choice">
          <legend class="sr-only">New or existing library</legend>
          <label :class="{ selected: mode === 'create' }">
            <input v-model="mode" type="radio" value="create" /> Start a new library
          </label>
          <label :class="{ selected: mode === 'open' }">
            <input v-model="mode" type="radio" value="open" @change="folderTouched = true; folder = ''" /> Open an existing library
          </label>
        </fieldset>

        <div class="field">
          <label for="folder">{{ mode === 'create' ? 'New library folder' : 'Library folder' }}</label>
          <div class="folder-row">
            <input id="folder" v-model="folder" class="input" autocomplete="off" spellcheck="false" @input="folderTouched = true" />
            <button v-if="isDesktop()" type="button" class="btn btn-secondary" @click="browse">Choose…</button>
          </div>
          <span class="hint">
            {{ mode === 'create' ? 'The folder will be created. It must be new or empty.' : 'Pick the folder you chose when you set up the journey.' }}
          </span>
        </div>

        <div class="footer">
          <button type="button" class="btn btn-secondary" :disabled="busy" @click="step = 1">Back</button>
          <button type="submit" class="btn btn-primary" :disabled="busy || !folder.trim()">
            {{ busy ? 'Working…' : mode === 'create' ? 'Create library' : 'Open library' }}
          </button>
        </div>
      </form>

      <!-- Step 3: the offline map (can be skipped and done later from Areas & transfers). -->
      <section v-else-if="step === 3" class="step">
        <p class="eyebrow">Step 3 of 6</p>
        <h1>{{ steps[2]?.label }}</h1>
        <p class="secondary">
          The map of the {{ t('places') }} is downloaded once and then works without the internet. You can also do this later.
        </p>
        <div class="card">
          <MapDownloadPanel @done="mapReady = true" />
        </div>
        <div class="footer">
          <button type="button" class="btn btn-secondary" @click="step++">{{ mapReady ? 'Next' : 'Skip for now' }}</button>
          <button type="button" class="btn btn-primary" @click="router.push('/inbox')">Go to the Inbox</button>
        </div>
      </section>

      <!-- Steps 4-6: later phases -->
      <section v-else class="step">
        <p class="eyebrow">Step {{ step }} of 6</p>
        <h1>{{ steps[step - 1]?.label }}</h1>
        <div class="card">
          <p>Your library is ready at <strong class="path">{{ library.status?.path }}</strong>.</p>
          <p class="secondary">This setup step is coming in a later version. You can start using the app now.</p>
        </div>
        <div class="footer">
          <button v-if="step < 6" type="button" class="btn btn-secondary" @click="step++">Skip for now</button>
          <span v-else />
          <button type="button" class="btn btn-primary" @click="router.push('/inbox')">Go to the Inbox</button>
        </div>
      </section>
    </main>

    <aside class="preview" aria-label="Preview of the follower site">
      <p class="eyebrow">Preview</p>
      <div class="preview-site">
        <div class="preview-head">
          <span class="preview-name">{{ previewName }}</span>
          <FamilyPill />
        </div>
        <p class="eyebrow">{{ form.journeyName || `The ${t('journey')}` }}</p>
        <h2>Following along, week by week</h2>
        <p class="secondary">{{ form.mainCity || 'Main city' }} · {{ form.lengthMonths ? `${form.lengthMonths} months` : '' }}</p>
      </div>
    </aside>
  </div>
</template>

<style scoped>
.setup { display: grid; grid-template-columns: 320px minmax(0, 1fr) 440px; min-height: 100vh; }
.rail { padding: 32px 24px; border-right: 1px solid var(--line); display: flex; flex-direction: column; gap: 28px; }
.steps { list-style: none; margin: 0; padding: 0; display: grid; gap: 4px; }
.steps li {
  display: flex; align-items: center; gap: 12px; min-height: 48px; padding: 0 12px;
  border-radius: 10px; font: 600 16px/1.2 var(--f-ui); color: var(--ink-2);
}
.steps li.current { background: var(--tint); color: var(--on-tint); }
.num {
  display: inline-grid; place-items: center; width: 30px; height: 30px; border-radius: 50%;
  border: 1.5px solid var(--line); font: 700 14px/1 var(--f-ui); flex: none;
}
.steps li.current .num, .steps li.done .num { background: var(--accent); color: var(--on-accent); border-color: var(--accent); }

.form { padding: 48px 56px; }
.step { display: grid; gap: 20px; max-width: 640px; }
.lead { margin: 0; font-size: 17px; }
.row { display: grid; grid-template-columns: repeat(auto-fit, minmax(160px, 1fr)); gap: 16px; align-items: start; }
.narrow { max-width: 180px; }
.footer { display: flex; justify-content: space-between; gap: 12px; margin-top: 12px; }
.folder-row { display: flex; gap: 10px; }
.folder-row .input { flex: 1; }
.choice { border: 0; padding: 0; margin: 0; display: flex; gap: 12px; flex-wrap: wrap; }
.choice label {
  display: flex; align-items: center; gap: 10px; min-height: 52px; padding: 0 18px; cursor: pointer;
  border: 2px solid var(--line); border-radius: var(--r-btn); background: var(--card); font: 600 16px/1 var(--f-ui);
}
.choice label.selected { border-color: var(--accent); }
.choice input { width: 20px; height: 20px; accent-color: var(--accent); }
.path { word-break: break-all; }
.card p { margin: 0 0 8px; }
.card p:last-child { margin: 0; }

.alert {
  display: grid; gap: 4px; margin-bottom: 24px; padding: 16px 18px; max-width: 640px;
  background: var(--tint); color: var(--on-tint); border-radius: var(--r-card);
  font: 500 16px/1.4 var(--f-ui);
}
.inline-error { margin: 0; color: var(--on-tint); background: var(--tint); padding: 12px 14px; border-radius: var(--r-card); font: 600 16px/1.4 var(--f-ui); }

.preview { background: var(--card); border-left: 1px solid var(--line); padding: 32px 28px; display: grid; align-content: start; gap: 16px; }
.preview-site { background: var(--page); border: 1px solid var(--line); border-radius: var(--r-card); padding: 22px; display: grid; gap: 10px; }
.preview-head { display: flex; justify-content: space-between; align-items: center; gap: 10px; }
.preview-name { font: 600 16px/1.2 var(--f-ui); }
.preview-site h2 { font-size: calc(26px * var(--scale)); }
.preview-site p { margin: 0; }

@media (max-width: 1180px) {
  .setup { grid-template-columns: 260px minmax(0, 1fr); }
  .preview { display: none; }
}
</style>
