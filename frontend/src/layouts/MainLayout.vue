<script setup lang="ts">
const { t, locale } = useI18n()
const router = useRouter()
const toast = useToast()

const authStore = useAuthStore()
const { canManageCourses, canManageUsers } = usePermissions()
const logoutMutation = useLogoutMutation()

const isDark = useDark()
const toggleDark = useToggle(isDark)
const mobileMenuVisible = ref(false)

function toggleLanguage() {
  const nextLocale = locale.value === 'cs' ? 'en' : 'cs'
  locale.value = nextLocale
  localStorage.setItem(LOCALE_STORAGE_KEY, nextLocale)
}

const navItems = computed(() => {
  const items = [
    {
      label: t('nav.home'),
      icon: 'oi oi-home',
      to: { name: 'home' },
    },
  ]

  if (canManageCourses.value) {
    items.push({
      label: t('nav.instructorZone'),
      icon: 'oi oi-briefcase',
      to: { name: 'instructor-dashboard' },
    })
  }

  if (canManageUsers.value) {
    items.push({
      label: t('nav.adminZone'),
      icon: 'oi oi-shield',
      to: { name: 'admin-dashboard' },
    })
  }

  return items
})

const roleSeverity = computed(() => {
  if (authStore.userRole === UserRoles.Admin) return 'danger'
  if (authStore.userRole === UserRoles.Instructor) return 'warn'
  if (authStore.userRole === UserRoles.Student) return 'info'
  return 'secondary'
})

const roleLabel = computed(() => {
  if (!authStore.userRole) return t('roles.guest')
  return t(`roles.${authStore.userRole}`)
})

async function handleLogout() {
  mobileMenuVisible.value = false

  try {
    await logoutMutation.mutateAsync()

    toast.add({
      severity: 'info',
      summary: t('auth.logoutSuccess'),
      life: 3000,
    })
  } catch (error) {
    toast.add({
      severity: 'error',
      summary: getApiErrorMessage(error, t('auth.logoutError')),
      life: 5000,
    })
  } finally {
    await router.push({ name: 'login' })
  }
}
</script>

<template>
  <div
    class="min-h-screen flex flex-col bg-surface-50 dark:bg-surface-950 text-surface-900 dark:text-surface-0"
  >
    <!-- Hlavní horní navigace -->
    <MainHeader
      :nav-items="navItems"
      :is-authenticated="authStore.isAuthenticated"
      :username="authStore.user?.username"
      :role-label="roleLabel"
      :role-severity="roleSeverity"
      :logout-pending="logoutMutation.isPending.value"
      :is-dark="isDark"
      @open-mobile-menu="mobileMenuVisible = true"
      @toggle-language="toggleLanguage"
      @toggle-dark="toggleDark()"
      @logout="handleLogout"
    />

    <!-- Mobilní navigace -->
    <MobileNavDrawer
      v-model:visible="mobileMenuVisible"
      :nav-items="navItems"
      :is-authenticated="authStore.isAuthenticated"
      :username="authStore.user?.username"
      :role-label="roleLabel"
      :role-severity="roleSeverity"
      :logout-pending="logoutMutation.isPending.value"
      @logout="handleLogout"
    />

    <!-- Obsah stránky -->
    <main class="flex-1 max-w-7xl w-full mx-auto px-4 sm:px-6 py-6">
      <RouterView />
    </main>
  </div>
</template>
