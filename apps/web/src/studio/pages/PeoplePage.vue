<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { api, toUserError, type UserFacingError } from '@shared/api/client'
import type { Person, PersonInput } from '@shared/api/types'
import { useTerms } from '@shared/terms/useTerms'
import { PERSON_ROLES, personRoleLabel } from '../people/labels'

const { t, template } = useTerms()

const people = ref<Person[]>([])
const loading = ref(true)
const error = ref<UserFacingError | null>(null)
const editingId = ref<string | null>(null)
const confirmDeleteId = ref<string | null>(null)
const blank = (): PersonInput => ({ displayName: '', role: 'Companion', hideNameInPublic: false })
const draft = reactive<PersonInput>(blank())
const adding = reactive<PersonInput>(blank())

async function load() {
  try {
    people.value = await api.get<Person[]>('/api/people')
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    loading.value = false
  }
}

async function add() {
  try {
    await api.post<Person>('/api/people', { ...adding })
    Object.assign(adding, blank())
    await load()
  } catch (e) {
    error.value = toUserError(e)
  }
}

function startEdit(p: Person) {
  editingId.value = p.id
  confirmDeleteId.value = null
  Object.assign(draft, { displayName: p.displayName, role: p.role, hideNameInPublic: p.hideNameInPublic })
}

async function save(id: string) {
  try {
    await api.put<Person>(`/api/people/${id}`, { ...draft })
    editingId.value = null
    await load()
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function remove(id: string) {
  try {
    await api.del(`/api/people/${id}`)
    confirmDeleteId.value = null
    await load()
  } catch (e) {
    error.value = toUserError(e)
  }
}

onMounted(load)
</script>

<template>
  <section class="people">
    <header>
      <h1>People &amp; privacy</h1>
      <p class="secondary">
        Everyone who appears in the {{ t('journey') }}: {{ t('companion') }}s, leaders, friends and family.
        Turn on <strong>Hide name in public</strong> for anyone whose name shouldn't appear in the Public edition.
      </p>
    </header>

    <div v-if="error" class="card problem" role="alert">
      <strong>{{ error.whatHappened }}</strong>
      <span>{{ error.whatToDo }}</span>
    </div>

    <form class="card add" @submit.prevent="add">
      <h2>Add someone</h2>
      <div class="row">
        <div class="field grow">
          <label for="new-name">Name</label>
          <input id="new-name" v-model="adding.displayName" class="input" maxlength="200" autocomplete="off" />
        </div>
        <div class="field">
          <label for="new-role">Role</label>
          <select id="new-role" v-model="adding.role" class="input">
            <option v-for="r in PERSON_ROLES" :key="r" :value="r">{{ personRoleLabel(template, r) }}</option>
          </select>
        </div>
      </div>
      <label class="check"><input v-model="adding.hideNameInPublic" type="checkbox" /> Hide name in public</label>
      <div><button type="submit" class="btn btn-primary" :disabled="!adding.displayName.trim()">Add</button></div>
    </form>

    <p v-if="loading" class="secondary">Loading…</p>
    <p v-else-if="people.length === 0" class="secondary">No one added yet.</p>

    <ul v-else class="list" aria-label="People">
      <li v-for="p in people" :key="p.id" class="card person">
        <form v-if="editingId === p.id" class="edit" @submit.prevent="save(p.id)">
          <div class="row">
            <div class="field grow">
              <label :for="`name-${p.id}`">Name</label>
              <input :id="`name-${p.id}`" v-model="draft.displayName" class="input" maxlength="200" />
            </div>
            <div class="field">
              <label :for="`role-${p.id}`">Role</label>
              <select :id="`role-${p.id}`" v-model="draft.role" class="input">
                <option v-for="r in PERSON_ROLES" :key="r" :value="r">{{ personRoleLabel(template, r) }}</option>
              </select>
            </div>
          </div>
          <label class="check"><input v-model="draft.hideNameInPublic" type="checkbox" /> Hide name in public</label>
          <div class="actions">
            <button type="submit" class="btn btn-primary">Save</button>
            <button type="button" class="btn btn-secondary" @click="editingId = null">Cancel</button>
          </div>
        </form>
        <template v-else>
          <div class="who">
            <strong class="name">{{ p.displayName }}</strong>
            <span class="secondary">{{ personRoleLabel(template, p.role) }}<template v-if="p.hideNameInPublic"> · name hidden in public</template></span>
          </div>
          <div class="actions">
            <button type="button" class="btn btn-secondary" :aria-label="`Edit ${p.displayName}`" @click="startEdit(p)">Edit</button>
            <button v-if="confirmDeleteId !== p.id" type="button" class="btn btn-secondary" :aria-label="`Remove ${p.displayName}`" @click="confirmDeleteId = p.id">Remove</button>
            <button v-else type="button" class="btn btn-primary" @click="remove(p.id)">Yes, remove {{ p.displayName }}</button>
          </div>
        </template>
      </li>
    </ul>
  </section>
</template>

<style scoped>
.people { display: grid; gap: 18px; max-width: 860px; }
header h1 { margin: 0 0 6px; }
header p { margin: 0; max-width: 70ch; }
.problem { display: grid; gap: 4px; border-color: var(--accent); }
.add, .edit { display: grid; gap: 12px; }
.add h2 { margin: 0; font: 600 18px/1.3 var(--f-ui); }
.row { display: flex; gap: 12px; flex-wrap: wrap; }
.grow { flex: 1 1 260px; }
.check { display: inline-flex; align-items: center; gap: 8px; min-height: 44px; font: 500 16px/1.3 var(--f-ui); cursor: pointer; }
.check input { width: 20px; height: 20px; accent-color: var(--accent); }
.list { list-style: none; padding: 0; margin: 0; display: grid; gap: 10px; }
.person { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
.person .edit { width: 100%; }
.who { display: grid; gap: 2px; }
.name { font: 600 17px/1.3 var(--f-ui); }
.actions { display: flex; gap: 8px; flex-wrap: wrap; }
</style>
