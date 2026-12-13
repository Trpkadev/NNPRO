<script setup lang="ts">
defineProps<{
  lessons: LessonSummaryResponseDto[]
}>()

const emit = defineEmits<{
  manageAttachments: [lesson: LessonSummaryResponseDto]
  edit: [lesson: LessonSummaryResponseDto]
  delete: [lesson: LessonSummaryResponseDto]
}>()

const { t } = useI18n()
</script>

<template>
  <div class="space-y-2">
    <p class="text-xs font-semibold uppercase tracking-wider text-surface-400">
      {{ t('lessons.lessons') }}
    </p>

    <p v-if="lessons.length === 0" class="text-xs text-surface-500 italic">
      {{ t('lessons.noLessons') }}
    </p>

    <div v-else class="space-y-2">
      <div
        v-for="lesson in lessons"
        :key="lesson.id"
        class="px-3.5 py-2.5 rounded-xl border border-surface-200 dark:border-surface-800 flex flex-wrap items-center justify-between gap-2"
      >
        <div class="flex items-center gap-2.5 min-w-0">
          <span class="text-xs font-bold text-surface-400">#{{ lesson.order }}</span>
          <span class="text-sm font-medium truncate">{{ lesson.title }}</span>
          <Tag v-if="lesson.hasVideo" value="Video" severity="info" class="text-xs" />
        </div>

        <div class="flex items-center gap-1.5">
          <Button
            :label="t('instructor.manageAttachments')"
            icon="oi oi-paperclip"
            size="small"
            severity="secondary"
            outlined
            @click="emit('manageAttachments', lesson)"
          />
          <Button
            icon="oi oi-pencil"
            severity="secondary"
            text
            rounded
            size="small"
            :aria-label="t('instructor.editLesson')"
            @click="emit('edit', lesson)"
          />
          <Button
            icon="oi oi-trash"
            severity="danger"
            text
            rounded
            size="small"
            :aria-label="t('common.delete')"
            @click="emit('delete', lesson)"
          />
        </div>
      </div>
    </div>
  </div>
</template>
