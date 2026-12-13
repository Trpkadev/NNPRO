<script setup lang="ts">
const { t } = useI18n()
const router = useRouter()
const toast = useToast()
const authStore = useAuthStore()

const updateCurrentUserMutation = useUpdateCurrentUserMutation()

const username = ref(authStore.user?.username ?? '')
const email = ref(authStore.user?.email ?? '')
const currentPassword = ref('')
const password = ref('')
const errorMessage = ref<string | null>(null)

watch(
  () => authStore.user,
  (u) => {
    if (u) {
      if (!username.value) username.value = u.username
      if (!email.value && u.email) email.value = u.email
    }
  },
)

async function handleUpdateProfile() {
  if (updateCurrentUserMutation.isPending.value) return

  errorMessage.value = null

  const trimmedUser = username.value.trim()
  const trimmedEmail = email.value.trim()

  if (trimmedUser.length < 3) {
    errorMessage.value = t('validation.minLength', { min: 3 })
    return
  }

  if (trimmedUser.includes('@')) {
    errorMessage.value = t('validation.usernameNoAt')
    return
  }

  if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(trimmedEmail)) {
    errorMessage.value = t('validation.email')
    return
  }

  if (currentPassword.value.length < 8) {
    errorMessage.value = t('validation.minLength', { min: 8 })
    return
  }

  if (password.value.length > 0 && password.value.length < 8) {
    errorMessage.value = t('validation.minLength', { min: 8 })
    return
  }

  try {
    await updateCurrentUserMutation.mutateAsync({
      username: trimmedUser,
      email: trimmedEmail,
      currentPassword: currentPassword.value,
      ...(password.value ? { password: password.value } : {}),
    })

    toast.add({
      severity: 'success',
      summary: t('profile.profileUpdatedRelogin'),
      life: 4000,
    })

    await router.replace({ name: 'login' })
  } catch (err) {
    const isConflict = isApiErrorStatus(err, 409)
    errorMessage.value = getApiErrorMessage(
      err,
      isConflict ? t('profile.identityConflictError') : t('profile.updateError'),
    )
  }
}
</script>

<template>
  <div class="space-y-4">
    <!-- Nastavení účtu -->
    <form
      class="rounded-2xl border border-surface-200 dark:border-surface-800 bg-surface-0 dark:bg-surface-900 p-5 sm:p-6 space-y-5"
      @submit.prevent="handleUpdateProfile"
    >
      <div class="flex items-center gap-3">
        <div
          class="w-10 h-10 rounded-xl bg-surface-100 dark:bg-surface-800 text-surface-600 dark:text-surface-300 flex items-center justify-center"
        >
          <i class="oi oi-cog text-lg" />
        </div>

        <div>
          <h2 class="text-lg font-bold">
            {{ t('profile.accountSettings') }}
          </h2>

          <p class="text-xs text-surface-500">
            {{ t('profile.accountSettingsDescription') }}
          </p>
        </div>
      </div>

      <Message v-if="errorMessage" severity="error" :closable="false">
        {{ errorMessage }}
      </Message>

      <div class="space-y-2">
        <label for="profile-username" class="block text-sm font-medium">
          {{ t('auth.usernameLabel') }}
        </label>

        <InputText
          id="profile-username"
          v-model="username"
          size="small"
          class="w-full"
          autocomplete="username"
          required
        />
      </div>

      <div class="space-y-2">
        <label for="profile-email" class="block text-sm font-medium">
          {{ t('auth.emailLabel') }}
        </label>

        <InputText
          id="profile-email"
          v-model="email"
          type="email"
          size="small"
          class="w-full"
          autocomplete="email"
          required
        />
      </div>

      <div class="space-y-2">
        <label for="profile-current-password" class="block text-sm font-medium">
          {{ t('profile.currentPasswordLabel') }}
        </label>

        <Password
          input-id="profile-current-password"
          v-model="currentPassword"
          :feedback="false"
          toggle-mask
          fluid
          autocomplete="current-password"
        />
      </div>

      <div class="space-y-2">
        <label for="profile-password" class="block text-sm font-medium">
          {{ t('profile.newPasswordLabel') }}
        </label>

        <Password
          input-id="profile-password"
          v-model="password"
          :feedback="false"
          toggle-mask
          fluid
          autocomplete="new-password"
        />
        <PasswordStrengthIndicator :password="password" />
      </div>

      <Button
        type="submit"
        :label="t('profile.updateProfileBtn')"
        icon="oi oi-check"
        size="small"
        class="w-full"
        :loading="updateCurrentUserMutation.isPending.value"
        :disabled="updateCurrentUserMutation.isPending.value"
      />
    </form>

    <!-- Kompaktní nebezpečná zóna -->
    <ProfileDangerZone @error="errorMessage = $event" />
  </div>
</template>
