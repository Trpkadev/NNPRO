<script setup lang="ts">
defineProps<{
  showEnroll: boolean
  enrollTestId?: string
  showBackToCatalog?: boolean
}>()

const emit = defineEmits<{
  enroll: []
  backToCatalog: []
}>()

const { t } = useI18n()
</script>

<template>
  <div
    class="p-6 rounded-2xl border border-surface-200 dark:border-surface-800 bg-surface-0 dark:bg-surface-900 text-center space-y-3"
  >
    <i class="oi oi-lock text-3xl text-surface-400" />

    <p data-testid="course-content-locked" class="font-semibold">
      {{ t('courses.contentLockedTitle') }}
    </p>

    <p class="text-sm text-surface-500">
      {{ t('courses.contentLockedDescription') }}
    </p>

    <div
      v-if="showEnroll || showBackToCatalog"
      class="flex flex-wrap items-center justify-center gap-2 pt-1"
    >
      <Button
        v-if="showEnroll"
        :data-testid="enrollTestId"
        :label="t('courses.enrollBtn')"
        icon="oi oi-user-plus"
        size="small"
        @click="emit('enroll')"
      />

      <Button
        v-if="showBackToCatalog"
        :label="t('courses.backToCatalog')"
        icon="oi oi-arrow-left"
        severity="secondary"
        outlined
        size="small"
        @click="emit('backToCatalog')"
      />
    </div>
  </div>
</template>
