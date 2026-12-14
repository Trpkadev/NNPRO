<script setup lang="ts">
const { t } = useI18n()
const toast = useToast()
const router = useRouter()
const authStore = useAuthStore()
const queryClient = useQueryClient()
const isOnline = useOnline()

useEventListener(window, OFFLINE_CHUNK_ERROR_EVENT, () => {
  toast.add({
    severity: 'warn',
    summary: t('offline.moduleUnavailable'),
    life: 4000,
  })
})

watch(isOnline, async (online, wasOnline) => {
  if (!online || wasOnline !== false) return

  toast.add({
    severity: 'success',
    summary: t('offline.reconnected'),
    life: 3000,
  })

  if (authStore.isOfflineSession) {
    await authStore.refreshTokens()

    const currentRoute = router.currentRoute.value
    if (!authStore.isAuthenticated && currentRoute.meta.requiresAuth) {
      await router.push({
        name: 'login',
        query: currentRoute.fullPath !== '/' ? { redirect: currentRoute.fullPath } : undefined,
      })
      return
    }
  }

  await queryClient.invalidateQueries()
})
</script>

<template>
  <div
    v-if="!isOnline"
    role="status"
    aria-live="polite"
    data-testid="offline-banner"
    class="sticky top-0 z-50 w-full bg-amber-500/95 dark:bg-amber-600/95 text-surface-950 dark:text-surface-0 px-4 py-2 text-xs sm:text-sm font-medium flex items-center justify-center gap-2 shadow-xs"
  >
    <i class="oi oi-wifi-slash shrink-0" aria-hidden="true" />
    <span>{{ t('offline.banner') }}</span>
  </div>
</template>
