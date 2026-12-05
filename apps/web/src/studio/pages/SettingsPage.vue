<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { appConfig } from '@shared/appConfig'
import { api, toUserError, type UserFacingError } from '@shared/api/client'
import type { JourneyUpdate } from '@shared/api/types'
import { THEMES, useTheme, type ThemeName } from '@shared/theme/useTheme'
import { useTerms } from '@shared/terms/useTerms'
import { useLibraryStore } from '../libraryStore'

const { theme, setTheme } = useTheme()
const { t, template } = useTerms()
const library = useLibraryStore()

const timeZones = (() => {
  try { return Intl.supportedValuesOf('timeZone') } catch { return ['UTC'] }
})()
const form = reactive<JourneyUpdate>({
  personTitle: null, personName: '', journeyName: '', mainCity: null, homeCity: null,
  startDate: '', plannedEndDate: null, timeZoneId: 'UTC', siteTitle: null,
})
const saved = ref(false)
const error = ref<UserFacingError | null>(null)

function fillFromLibrary() {
  const j = library.status?.journey
  if (!j) return
  Object.assign(form, {
    personTitle: j.personTitle, personName: j.personName, journeyName: j.journeyName, mainCity: j.mainCity,
    homeCity: j.homeCity, startDate: j.startDate, plannedEndDate: j.plannedEndDate, timeZoneId: j.timeZoneId, siteTitle: j.siteTitle,
  })
}

async function saveJourney() {
  saved.value = false
  try {
    await api.put('/api/journey', { ...form, plannedEndDate: form.plannedEndDate || null })
    await library.refresh()
    fillFromLibrary()
    saved.value = true
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  }
}

onMounted(async () => {
  if (!library.status) await library.refresh()
  fillFromLibrary()
})

/** The look is the journey's: the studio, the preview and the exported site all use it. */
async function chooseTheme(name: ThemeName) {
  setTheme(name)
  try {
    await api.put('/api/journey/theme', { theme: name })
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  }
}

const themeInfo: Record<ThemeName, { name: string; blurb: string }> = {
  keepsake: { name: 'Keepsake', blurb: 'Warm family album: cream pages and photos as prints.' },
  starlight: { name: 'Starlight', blurb: 'Dark and cinematic: night pages, borderless photos.' },
}
</script>

<template>
  <section class="settings">
    <h1>Settings</h1>

    <form class="card journey" aria-labelledby="journey-h" @submit.prevent="saveJourney">
      <h2 id="journey-h">The {{ t('journey') }}</h2>
      <div v-if="error" class="problem" role="alert">
        <strong>{{ error.whatHappened }}</strong> <span>{{ error.whatToDo }}</span>
      </div>
      <div class="row">
        <div v-if="template.personTitles.length" class="field">
          <label for="s-title">Title</label>
          <select id="s-title" v-model="form.personTitle" class="input">
            <option :value="null">None</option>
            <option v-for="pt in template.personTitles" :key="pt" :value="pt">{{ pt }}</option>
          </select>
        </div>
        <div class="field grow">
          <label for="s-name">Their name</label>
          <input id="s-name" v-model="form.personName" class="input" maxlength="200" />
        </div>
      </div>
      <div class="field">
        <label for="s-jname">{{ t('journey', { capitalize: true }) }} name</label>
        <input id="s-jname" v-model="form.journeyName" class="input" maxlength="200" />
      </div>
      <div class="row">
        <div class="field grow">
          <label for="s-city">Main city</label>
          <input id="s-city" v-model="form.mainCity" class="input" />
        </div>
        <div class="field grow">
          <label for="s-home">Home town</label>
          <input id="s-home" v-model="form.homeCity" class="input" />
        </div>
      </div>
      <div class="row">
        <div class="field">
          <label for="s-start">Start date</label>
          <input id="s-start" v-model="form.startDate" type="date" class="input" />
        </div>
        <div class="field">
          <label for="s-end">Planned end date</label>
          <input id="s-end" v-model="form.plannedEndDate" type="date" class="input" />
        </div>
      </div>
      <div class="field">
        <label for="s-tz">Their local time zone</label>
        <select id="s-tz" v-model="form.timeZoneId" class="input">
          <option v-for="z in timeZones" :key="z" :value="z">{{ z.replaceAll('_', ' ') }}</option>
        </select>
        <span class="hint">Photos without a time zone are read in this one. Week numbers count from the start date.</span>
      </div>
      <div class="field">
        <label for="s-site">Website title</label>
        <input id="s-site" v-model="form.siteTitle" class="input" />
      </div>
      <div class="save-row">
        <button type="submit" class="btn btn-primary">Save</button>
        <span v-if="saved" class="secondary" role="status">Saved.</span>
      </div>
    </form>

    <fieldset class="card themes">
      <legend><h2>Look</h2></legend>
      <label v-for="name in THEMES" :key="name" class="theme-card" :class="{ selected: theme === name }" :data-theme="name">
        <input type="radio" name="theme" class="sr-only" :value="name" :checked="theme === name" @change="chooseTheme(name)" />
        <span class="swatches" aria-hidden="true">
          <span style="background: var(--page)" /><span style="background: var(--card)" />
          <span style="background: var(--accent)" /><span style="background: var(--star)" />
        </span>
        <span class="theme-name">{{ themeInfo[name].name }}</span>
        <span class="blurb">{{ themeInfo[name].blurb }}</span>
      </label>
    </fieldset>

    <div class="card">
      <h2>Library</h2>
      <p class="secondary">Everything for this journey is kept in one folder on this computer:</p>
      <p class="path">{{ library.status?.path }}</p>
    </div>

    <p class="secondary">{{ appConfig.appName }} version {{ appConfig.version }}</p>
  </section>
</template>

<style scoped>
.settings { display: grid; gap: 22px; max-width: 820px; }
.themes { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin: 0; }
.themes legend { padding: 0; margin-bottom: 12px; float: left; width: 100%; }
.theme-card {
  display: grid; gap: 8px; padding: 18px; cursor: pointer;
  background: var(--page); color: var(--ink);
  border: 2.5px solid var(--line); border-radius: var(--r-card);
}
.theme-card.selected { border-color: var(--accent); }
.theme-card:focus-within { outline: 3px solid var(--accent); outline-offset: 2px; }
.swatches { display: flex; gap: 6px; }
.swatches span { width: 28px; height: 28px; border-radius: 50%; border: 1px solid var(--line); }
.theme-name { font: 400 calc(24px * var(--scale)) / 1.1 var(--f-display); }
.blurb { font: 500 15px/1.4 var(--f-ui); color: var(--ink-2); }
.path { font: 600 16px/1.4 var(--f-ui); word-break: break-all; margin: 0; }
.journey { display: grid; gap: 14px; }
.journey h2 { margin: 0; }
.row { display: flex; gap: 12px; flex-wrap: wrap; }
.grow { flex: 1 1 240px; }
.problem { display: grid; gap: 4px; }
.save-row { display: flex; align-items: center; gap: 12px; }
</style>
