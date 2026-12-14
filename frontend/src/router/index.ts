import { createRouter, createWebHistory } from 'vue-router'

const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes,
})

router.beforeEach(async (to) => {
  const authStore = useAuthStore()

  // Po obnovení stránky (F5) zavoláme /api/auth/refresh pro získání access tokenu do paměti
  if (!authStore.isInitialized) {
    await authStore.initializeAuth()
  } else if (!authStore.isAuthenticated && authStore.token && !isBrowserOffline()) {
    // Pokud access token v paměti mezitím vypršel a jsme online, zkusíme tichý refresh
    await authStore.refreshTokens()
  }

  // Routa vyžaduje přihlášení
  if (to.meta.requiresAuth && !authStore.isAuthenticated) {
    return {
      name: 'login',
      query: to.fullPath !== '/' ? { redirect: to.fullPath } : undefined,
    }
  }

  // Routa je pouze pro nepřihlášené (login, register)
  if (to.meta.guestOnly && authStore.isAuthenticated) {
    return { name: 'home' }
  }

  // Kontrola oprávnění podle rolí (RBAC)
  if (to.meta.roles && to.meta.roles.length > 0) {
    if (!authStore.hasAnyRole(to.meta.roles)) {
      return { name: 'forbidden' }
    }
  }
})

router.onError((error) => {
  handleChunkLoadError(error)
})

export default router
