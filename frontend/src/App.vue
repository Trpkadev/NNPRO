<script setup lang="ts">
import { VueQueryDevtools } from '@tanstack/vue-query-devtools'

const showQueryDevtools = import.meta.env.DEV && import.meta.env.VITE_PLAYWRIGHT !== '1'

// Aktualizace atributu lang v HTML dokumentu při změně locale
const { locale } = useI18n()
watch(
  locale,
  (newLocale) => {
    document.documentElement.setAttribute('lang', newLocale)
  },
  { immediate: true },
)
</script>

<template>
  <!-- Globální kontejnery pro OpenVue Toast notifikace a dialogy -->
  <Toast />
  <ConfirmDialog />
  <OfflineBanner />

  <!-- Hlavní kontejner aplikace, kam se vykreslují routes -->
  <div class="bg-surface-0 dark:bg-surface-950 text-surface-900 dark:text-surface-0">
    <RouterView />
  </div>

  <VueQueryDevtools v-if="showQueryDevtools" />
</template>
