<script setup lang="ts">
const emit = defineEmits<{
  error: [message: string]
}>()

const { t } = useI18n()
const router = useRouter()
const confirm = useConfirm()

const deleteCurrentUserMutation = useDeleteCurrentUserMutation()

function confirmDeleteAccount() {
  confirm.require({
    header: t('common.confirmDeleteTitle'),
    message: t('profile.deleteAccountConfirm'),
    acceptLabel: t('common.delete'),
    rejectLabel: t('common.cancel'),
    acceptProps: { severity: 'danger' },

    accept: async () => {
      try {
        await deleteCurrentUserMutation.mutateAsync()
        await router.replace({ name: 'login' })
      } catch (err) {
        const isConflict = isApiErrorStatus(err, 409)
        emit(
          'error',
          getApiErrorMessage(err, isConflict ? t('profile.deleteConflictError') : undefined),
        )
      }
    },
  })
}
</script>

<template>
  <details
    class="group rounded-2xl border border-surface-200 dark:border-surface-800 bg-surface-0 dark:bg-surface-900 overflow-hidden"
  >
    <summary
      class="flex items-center gap-3 p-4 cursor-pointer list-none text-sm font-medium text-surface-600 dark:text-surface-400 hover:bg-surface-50 dark:hover:bg-surface-800/50"
    >
      <i class="oi oi-shield text-red-500" />

      <span class="flex-1">
        {{ t('profile.dangerZone') }}
      </span>

      <i class="oi oi-chevron-down group-open:rotate-180 transition-transform" />
    </summary>

    <div class="p-4 pt-3 border-t border-surface-200 dark:border-surface-800 space-y-3">
      <p class="text-xs text-surface-500">
        {{ t('profile.deleteAccountDesc') }}
      </p>

      <Button
        :label="t('profile.deleteAccountBtn')"
        icon="oi oi-trash"
        severity="danger"
        outlined
        size="small"
        :loading="deleteCurrentUserMutation.isPending.value"
        @click="confirmDeleteAccount"
      />
    </div>
  </details>
</template>
