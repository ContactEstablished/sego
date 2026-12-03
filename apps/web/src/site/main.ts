import { createApp } from 'vue'
import '@shared/theme/fonts'
import '@shared/theme/tokens.css'
import '@shared/theme/base.css'
import { applyTheme } from '@shared/theme/useTheme'
import App from './App.vue'
import { router } from './router'

applyTheme()
createApp(App).use(router).mount('#app')
