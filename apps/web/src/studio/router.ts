import { createRouter, createWebHashHistory, type RouteRecordRaw } from 'vue-router'
import { useLibraryStore } from './libraryStore'

// Hash history: works when served by the API and needs no server-side fallback routes.
const routes: RouteRecordRaw[] = [
  { path: '/', redirect: '/inbox' },
  { path: '/setup', name: 'setup', component: () => import('./pages/SetupPage.vue'), meta: { bare: true } },
  { path: '/inbox', name: 'inbox', component: () => import('./pages/InboxPage.vue') },
  { path: '/letters', name: 'letters', component: () => import('./pages/LettersPage.vue') },
  { path: '/hallmarks', name: 'hallmarks', component: () => import('./pages/HallmarksPage.vue') },
  { path: '/areas', name: 'areas', component: () => import('./pages/AreasPage.vue') },
  { path: '/people', name: 'people', component: () => import('./pages/PeoplePage.vue') },
  { path: '/export', name: 'export', component: () => import('./pages/ExportPage.vue') },
  { path: '/settings', name: 'settings', component: () => import('./pages/SettingsPage.vue') },
  { path: '/:pathMatch(.*)*', redirect: '/inbox' },
]

export const router = createRouter({ history: createWebHashHistory(), routes })

// No library open yet -> first-run Setup.
router.beforeEach(async (to) => {
  const library = useLibraryStore()
  if (!library.status) {
    try {
      await library.refresh()
    } catch {
      return true // the page shows the connection error
    }
  }
  if (!library.status?.open && to.name !== 'setup') return { name: 'setup' }
  return true
})
