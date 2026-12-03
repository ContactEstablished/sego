<script setup lang="ts">
import { appConfig } from '@shared/appConfig'
import { THEMES, useTheme, type ThemeName } from '@shared/theme/useTheme'
import { useLibraryStore } from '../libraryStore'

const { theme, setTheme } = useTheme()
const library = useLibraryStore()

const themeInfo: Record<ThemeName, { name: string; blurb: string }> = {
  keepsake: { name: 'Keepsake', blurb: 'Warm family album: cream pages and photos as prints.' },
  starlight: { name: 'Starlight', blurb: 'Dark and cinematic: night pages, borderless photos.' },
}
</script>

<template>
  <section class="settings">
    <h1>Settings</h1>

    <fieldset class="card themes">
      <legend><h2>Look</h2></legend>
      <label v-for="name in THEMES" :key="name" class="theme-card" :class="{ selected: theme === name }" :data-theme="name">
        <input type="radio" name="theme" class="sr-only" :value="name" :checked="theme === name" @change="setTheme(name)" />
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
</style>
