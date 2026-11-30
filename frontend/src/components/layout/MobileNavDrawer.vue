<script setup lang="ts">
const visible = defineModel<boolean>('visible', { default: false })

defineProps<{
  navItems: Array<{ label: string; icon: string; to: { name: string } }>
  isAuthenticated: boolean
  username?: string
  roleLabel: string
  roleSeverity: 'danger' | 'warn' | 'info' | 'secondary'
  logoutPending: boolean
}>()

const emit = defineEmits<{
  logout: []
}>()

const { t } = useI18n()
const route = useRoute()
const router = useRouter()
</script>

<template>
  <Drawer v-model:visible="visible" :header="t('app.name')">
    <div class="flex flex-col h-full justify-between">
      <!-- Hlavní navigace -->
      <div class="space-y-1">
        <RouterLink
          v-for="item in navItems"
          :key="item.to.name"
          :to="item.to"
          class="px-3.5 py-2.5 rounded-lg text-sm font-medium transition-colors flex items-center gap-3 no-underline"
          :class="
            route.name === item.to.name
              ? 'bg-primary/10 text-primary font-semibold'
              : 'text-surface-700 dark:text-surface-200 hover:bg-surface-100 dark:hover:bg-surface-800'
          "
          @click="visible = false"
        >
          <i :class="item.icon" />
          <span>{{ item.label }}</span>
        </RouterLink>
      </div>

      <!-- Uživatelská část -->
      <div class="pt-4 border-t border-surface-200 dark:border-surface-800 space-y-3">
        <template v-if="isAuthenticated">
          <!-- Klikací profil uživatele -->
          <RouterLink
            :to="{ name: 'profile' }"
            :aria-label="t('nav.profile')"
            class="flex items-center gap-3 px-3 py-3 rounded-xl no-underline transition-colors"
            :class="
              route.name === 'profile'
                ? 'bg-primary/10'
                : 'hover:bg-surface-100 dark:hover:bg-surface-800'
            "
            @click="visible = false"
          >
            <div
              class="w-10 h-10 rounded-full bg-primary/10 text-primary flex items-center justify-center shrink-0"
            >
              <i class="oi oi-user text-lg" />
            </div>

            <div class="flex-1 min-w-0">
              <p
                class="text-sm font-semibold truncate text-surface-900 dark:text-surface-0"
                :class="route.name === 'profile' ? 'text-primary' : ''"
              >
                {{ username }}
              </p>

              <Tag :value="roleLabel" :severity="roleSeverity" class="text-xs mt-1" />
            </div>

            <i class="oi oi-chevron-right text-surface-400" />
          </RouterLink>

          <!-- Odhlášení -->
          <Button
            :label="t('nav.logout')"
            icon="oi oi-sign-out"
            severity="danger"
            outlined
            class="w-full"
            :loading="logoutPending"
            @click="emit('logout')"
          />
        </template>

        <!-- Nepřihlášený uživatel -->
        <template v-else>
          <div class="flex flex-col gap-2">
            <Button
              :label="t('nav.login')"
              icon="oi oi-sign-in"
              outlined
              class="w-full"
              @click="
                () => {
                  visible = false
                  router.push({ name: 'login' })
                }
              "
            />

            <Button
              :label="t('nav.register')"
              icon="oi oi-user-plus"
              class="w-full"
              @click="
                () => {
                  visible = false
                  router.push({ name: 'register' })
                }
              "
            />
          </div>
        </template>
      </div>
    </div>
  </Drawer>
</template>
