<script setup lang="ts">
defineProps<{
  instructors: CourseInstructorResponseDto[]
  loading: boolean
  fetching: boolean
  isError: boolean
  error: unknown
  isSaving: boolean
  removingInstructorId: number | null
}>()

const emit = defineEmits<{
  refresh: []
  remove: [instructor: CourseInstructorResponseDto]
}>()

const { t } = useI18n()
</script>

<template>
  <div
    class="p-5 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 space-y-4"
  >
    <div class="flex items-center justify-between gap-3">
      <h3 class="font-bold">
        {{ t('instructor.assignedInstructorsTitle') }}
      </h3>

      <Button
        icon="oi oi-refresh"
        severity="secondary"
        text
        size="small"
        :aria-label="t('instructor.refreshInstructors')"
        :loading="fetching"
        :disabled="fetching"
        @click="emit('refresh')"
      />
    </div>

    <Message v-if="isError" severity="error" :closable="false">
      {{ getApiErrorMessage(error) }}
    </Message>

    <div v-if="loading" class="space-y-2">
      <Skeleton v-for="n in 2" :key="n" height="3rem" />
    </div>

    <p v-else-if="!isError && instructors.length === 0" class="text-sm text-surface-500">
      {{ t('instructor.noAssignedInstructors') }}
    </p>

    <div v-else-if="!isError" class="space-y-2">
      <div
        v-for="instructor in instructors"
        :key="instructor.id"
        class="flex items-center justify-between gap-3 p-3 rounded-xl border border-surface-200 dark:border-surface-800"
      >
        <div class="min-w-0">
          <p class="font-medium text-sm truncate">
            {{ instructor.username }}
          </p>
          <p class="text-xs text-surface-500">ID: {{ instructor.id }}</p>
        </div>

        <Button
          icon="oi oi-trash"
          severity="danger"
          text
          rounded
          size="small"
          :aria-label="t('common.delete')"
          :loading="removingInstructorId === instructor.id"
          :disabled="isSaving"
          @click="emit('remove', instructor)"
        />
      </div>
    </div>
  </div>
</template>
