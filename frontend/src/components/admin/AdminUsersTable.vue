<script setup lang="ts">
defineProps<{
  users: UserResponseDto[]
  pagination: PaginationMetadata | null
  loading: boolean
}>()

const emit = defineEmits<{
  edit: [userId: number]
  delete: [user: UserResponseDto]
  'update:page': [page: number]
}>()

const { t } = useI18n()

function getRoleSeverity(role: string) {
  if (role === UserRoles.Admin) return 'danger'
  if (role === UserRoles.Instructor) return 'warn'
  return 'info'
}
</script>

<template>
  <div
    class="rounded-2xl border border-surface-200 dark:border-surface-800 bg-surface-0 dark:bg-surface-900 overflow-hidden p-4 space-y-4"
  >
    <DataTable :value="users" striped-rows responsive-layout="scroll">
      <Column field="id" :header="t('admin.id')" />
      <Column field="username" :header="t('admin.username')">
        <template #body="{ data }">
          <span class="font-semibold">{{ data.username }}</span>
        </template>
      </Column>
      <Column field="email" :header="t('admin.email')" />
      <Column field="role" :header="t('admin.role')">
        <template #body="{ data }">
          <Tag :value="data.role" :severity="getRoleSeverity(data.role)" />
        </template>
      </Column>
      <Column field="enrollmentCount" :header="t('admin.enrollmentsCount')" />
      <Column field="activeSessionCount" :header="t('admin.activeSessionsCount')" />
      <Column :header="t('common.actions')">
        <template #body="{ data }">
          <div class="flex items-center gap-1.5">
            <Button
              :label="t('common.edit')"
              icon="oi oi-cog"
              size="small"
              severity="secondary"
              outlined
              @click="emit('edit', data.id)"
            />
            <Button
              icon="oi oi-trash"
              severity="danger"
              text
              rounded
              size="small"
              :aria-label="t('common.delete')"
              @click="emit('delete', data)"
            />
          </div>
        </template>
      </Column>
    </DataTable>

    <PaginationControls
      :pagination="pagination"
      :loading="loading"
      @update:page="emit('update:page', $event)"
    />
  </div>
</template>
