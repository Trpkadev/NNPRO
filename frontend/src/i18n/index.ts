import { createI18n } from 'vue-i18n'
import cs from './locales/cs.json'
import en from './locales/en.json'

export const LOCALE_STORAGE_KEY = 'app_locale'
export type SupportedLocale = 'cs' | 'en'

function getInitialLocale(): SupportedLocale {
  if (typeof window !== 'undefined' && window.localStorage) {
    const saved = window.localStorage.getItem(LOCALE_STORAGE_KEY)
    if (saved === 'cs' || saved === 'en') {
      return saved
    }
  }
  return 'cs'
}

const messages = {
  cs: cs,
  en: en,
} as const

export const i18n = createI18n({
  legacy: false, // Nutné pro Composition API
  locale: getInitialLocale(),
  fallbackLocale: 'en',
  messages,
})
