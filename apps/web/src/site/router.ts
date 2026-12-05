import { createRouter, createWebHashHistory } from 'vue-router'

// Hash history so an exported site works from a web host *and* straight from a folder (file://).
export const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    { path: '/', name: 'home', component: () => import('./pages/HomePage.vue') },
    { path: '/map', name: 'map', component: () => import('./pages/MapPage.vue') },
    { path: '/timeline', name: 'timeline', component: () => import('./pages/TimelinePage.vue') },
    { path: '/letters', redirect: { path: '/timeline', query: { show: 'letters' } } },
    { path: '/letter/:week', name: 'letter', component: () => import('./pages/LetterPage.vue'), props: true },
    { path: '/highlights', name: 'highlights', component: () => import('./pages/HighlightsPage.vue') },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})
