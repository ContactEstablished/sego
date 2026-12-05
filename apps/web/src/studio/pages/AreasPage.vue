<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { api, toUserError, type UserFacingError } from '@shared/api/client'
import type { Chapter, ChapterInput, ChapterPersonRole, Person } from '@shared/api/types'
import { useTerms } from '@shared/terms/useTerms'
import { CHAPTER_KINDS, CHAPTER_PERSON_ROLES, chapterKindLabel, chapterPersonRoleLabel } from '../people/labels'

const { t, template } = useTerms()

const chapters = ref<Chapter[]>([])
const people = ref<Person[]>([])
const loading = ref(true)
const error = ref<UserFacingError | null>(null)
/** Id of the chapter being edited, or 'new' for the add form. */
const editing = ref<string | null>(null)
const confirmDeleteId = ref<string | null>(null)
const draft = reactive<ChapterInput>({ kind: 'Transfer', number: null, name: '', startDate: '', endDate: null, notes: null, people: [] })

const peopleById = computed(() => new Map(people.value.map((p) => [p.id, p])))

async function load() {
  try {
    ;[chapters.value, people.value] = await Promise.all([api.get<Chapter[]>('/api/chapters'), api.get<Person[]>('/api/people')])
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    loading.value = false
  }
}

function fill(src: ChapterInput) {
  Object.assign(draft, { ...src, people: src.people.map((p) => ({ ...p })) })
}

async function startAdd() {
  try {
    fill(await api.get<ChapterInput>('/api/chapters/next'))
    editing.value = 'new'
    confirmDeleteId.value = null
  } catch (e) {
    error.value = toUserError(e)
  }
}

function startEdit(c: Chapter) {
  fill(c)
  editing.value = c.id
  confirmDeleteId.value = null
}

function hasPerson(id: string) {
  return draft.people.some((p) => p.personId === id)
}

function togglePerson(id: string, on: boolean) {
  if (on && !hasPerson(id)) draft.people.push({ personId: id, role: 'Companion' })
  if (!on) draft.people = draft.people.filter((p) => p.personId !== id)
}

function setRole(id: string, role: ChapterPersonRole) {
  const p = draft.people.find((x) => x.personId === id)
  if (p) p.role = role
}

async function save() {
  const body = { ...draft, endDate: draft.endDate || null, notes: draft.notes || null }
  try {
    if (editing.value === 'new') await api.post<Chapter>('/api/chapters', body)
    else await api.put<Chapter>(`/api/chapters/${editing.value}`, body)
    editing.value = null
    await load()
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function remove(id: string) {
  try {
    await api.del(`/api/chapters/${id}`)
    confirmDeleteId.value = null
    await load()
  } catch (e) {
    error.value = toUserError(e)
  }
}

function formatDate(iso: string | null): string {
  if (!iso) return '…'
  return new Date(`${iso}T00:00:00`).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' })
}

function companions(c: Chapter): string {
  return c.people
    .map((p) => {
      const person = peopleById.value.get(p.personId)
      if (!person) return null
      return p.role === 'Companion' ? person.displayName : `${person.displayName} (${chapterPersonRoleLabel(template.value, p.role).toLowerCase()})`
    })
    .filter(Boolean)
    .join(', ')
}

onMounted(load)
</script>

<template>
  <section class="chapters">
    <header>
      <h1>{{ t('places', { capitalize: true }) }} &amp; {{ t('chapters') }}</h1>
      <p class="secondary">
        Every {{ t('chapter') }} with its dates and {{ t('companion') }}s. Drawing each {{ t('place') }} on the map comes in a later version.
      </p>
    </header>

    <div v-if="error" class="card problem" role="alert">
      <strong>{{ error.whatHappened }}</strong>
      <span>{{ error.whatToDo }}</span>
    </div>

    <div>
      <button v-if="editing !== 'new'" type="button" class="btn btn-primary" @click="startAdd">Add {{ t('chapter') }}</button>
    </div>

    <!-- One editor, shown in place of the row being edited (or at the top when adding). -->
    <template v-for="slot in ['new', ...chapters.map((c) => c.id)]" :key="slot">
      <form v-if="editing === slot" class="card editor" :aria-label="slot === 'new' ? `New ${t('chapter')}` : `Edit ${draft.name}`" @submit.prevent="save">
        <div class="row">
          <div class="field">
            <label for="ch-kind">Kind</label>
            <select id="ch-kind" v-model="draft.kind" class="input">
              <option v-for="k in CHAPTER_KINDS" :key="k" :value="k">{{ chapterKindLabel(template, k) }}</option>
            </select>
          </div>
          <div class="field grow">
            <label for="ch-name">Name</label>
            <input id="ch-name" v-model="draft.name" class="input" maxlength="200" />
          </div>
        </div>
        <div class="row">
          <div class="field">
            <label for="ch-start">Start date</label>
            <input id="ch-start" v-model="draft.startDate" type="date" class="input" required />
          </div>
          <div class="field">
            <label for="ch-end">End date</label>
            <input id="ch-end" v-model="draft.endDate" type="date" class="input" />
          </div>
        </div>

        <fieldset class="who">
          <legend>Who was there</legend>
          <p v-if="people.length === 0" class="secondary">
            Add {{ t('companion') }}s on the <RouterLink to="/people">People &amp; privacy</RouterLink> page first.
          </p>
          <div v-for="p in people" :key="p.id" class="who-row">
            <label class="check">
              <input type="checkbox" :checked="hasPerson(p.id)" @change="togglePerson(p.id, ($event.target as HTMLInputElement).checked)" />
              {{ p.displayName }}
            </label>
            <select v-if="hasPerson(p.id)" class="input small" :aria-label="`${p.displayName}'s role`"
                    :value="draft.people.find((x) => x.personId === p.id)?.role"
                    @change="setRole(p.id, ($event.target as HTMLSelectElement).value as ChapterPersonRole)">
              <option v-for="r in CHAPTER_PERSON_ROLES" :key="r" :value="r">{{ chapterPersonRoleLabel(template, r) }}</option>
            </select>
          </div>
        </fieldset>

        <div class="field">
          <label for="ch-notes">Notes</label>
          <textarea id="ch-notes" v-model="draft.notes" class="input" rows="2" />
        </div>

        <div class="actions">
          <button type="submit" class="btn btn-primary">Save</button>
          <button type="button" class="btn btn-secondary" @click="editing = null">Cancel</button>
        </div>
      </form>
    </template>

    <p v-if="loading" class="secondary">Loading…</p>
    <ol v-else class="list" :aria-label="t('chapters', { capitalize: true })">
      <template v-for="c in chapters" :key="c.id">
        <li v-if="editing !== c.id" class="card chapter">
          <div class="info">
            <span class="kind secondary">{{ chapterKindLabel(template, c.kind) }}</span>
            <strong class="name">{{ c.name }}</strong>
            <span class="secondary">{{ formatDate(c.startDate) }} – {{ formatDate(c.endDate) }}</span>
            <span v-if="c.people.length" class="secondary">With {{ companions(c) }}</span>
          </div>
          <div class="actions">
            <button type="button" class="btn btn-secondary" :aria-label="`Edit ${c.name}`" @click="startEdit(c)">Edit</button>
            <button v-if="confirmDeleteId !== c.id" type="button" class="btn btn-secondary" :aria-label="`Delete ${c.name}`" @click="confirmDeleteId = c.id">Delete</button>
            <button v-else type="button" class="btn btn-primary" @click="remove(c.id)">Yes, delete {{ c.name }}</button>
          </div>
        </li>
      </template>
    </ol>
  </section>
</template>

<style scoped>
.chapters { display: grid; gap: 18px; max-width: 900px; }
header h1 { margin: 0 0 6px; }
header p { margin: 0; max-width: 70ch; }
.problem { display: grid; gap: 4px; border-color: var(--accent); }
.editor { display: grid; gap: 14px; }
.row { display: flex; gap: 12px; flex-wrap: wrap; }
.grow { flex: 1 1 260px; }
.who { border: 0; padding: 0; margin: 0; display: grid; gap: 4px; }
.who legend { font: 600 16px/1.3 var(--f-ui); margin-bottom: 6px; }
.who p { margin: 0; }
.who-row { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
.check { display: inline-flex; align-items: center; gap: 8px; min-height: 44px; font: 500 16px/1.3 var(--f-ui); cursor: pointer; }
.check input { width: 20px; height: 20px; accent-color: var(--accent); }
.small { width: auto; min-width: 160px; }
.list { list-style: none; padding: 0; margin: 0; display: grid; gap: 10px; }
.chapter { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
.info { display: grid; gap: 2px; }
.kind { font-size: 13px; text-transform: uppercase; letter-spacing: .06em; }
.name { font: 600 18px/1.3 var(--f-ui); }
.actions { display: flex; gap: 8px; flex-wrap: wrap; }
</style>
