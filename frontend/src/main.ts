import './assets/main.css'

import { createApp } from 'vue'
import { createPinia } from 'pinia'
import OpenVue from 'openvue/config'
import Aura from '@openvue/themes/aura'
import { VueQueryPlugin, QueryClient } from '@tanstack/vue-query'

import App from './App.vue'
import router from './router'
import { i18n } from './i18n'
import { ConfirmationService, ToastService } from 'openvue'

// Zachytí selhání Vite dynamického importu / CSS preloadu (např. offline nebo po novém deployi)
window.addEventListener('vite:preloadError', (event) => {
  event.preventDefault()
  handleChunkLoadError(event.payload ?? new Error('Failed to fetch dynamically imported module'))
})

const app = createApp(App)

// Konfigurace TanStack Vue Query
// networkMode: 'always' umožní Service Workeru obsloužit offline dotazy z CacheStorage
// a při nedostupných datech okamžitě zobrazit chybu místo prázdné stránky nebo zaseknutého tlačítka.
const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 1000 * 60 * 5, // 5 minut
      gcTime: 1000 * 60 * 60, // 1 hodina v paměti pro plynulé přepínání offline
      networkMode: 'always',
      retry: (failureCount, error) => !isOfflineNetworkError(error) && failureCount < 1,
      refetchOnWindowFocus: false,
      refetchOnReconnect: true,
    },
    mutations: {
      networkMode: 'always',
    },
  },
})

app.use(createPinia())
app.use(router)
app.use(i18n)
app.use(VueQueryPlugin, { queryClient })
app.use(ToastService)
app.use(ConfirmationService)

// Konfigurace OpenVue
app.use(OpenVue, {
  theme: {
    preset: Aura,
    options: {
      darkModeSelector: '.dark',
      cssLayer: {
        name: 'openvue',
        order: 'theme, base, openvue, components, utilities',
      },
    },
  },
})

app.config.errorHandler = (err, instance, info) => {
  // pro vývoj
  console.error('Globální chyba Vue:', err, info)
}

app.mount('#app')
