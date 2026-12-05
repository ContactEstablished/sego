import { createApp } from 'vue'
import '@shared/theme/fonts'
import '@shared/theme/tokens.css'
import '@shared/theme/base.css'
import { applyTheme, useTheme } from '@shared/theme/useTheme'
import App from './App.vue'
import { exported } from './data/siteData'
import { router } from './router'

// An exported site wears the journey's look; the preview follows the studio's.
if (exported) useTheme().setTheme(exported.theme, false)
applyTheme()
createApp(App).use(router).mount('#app')
