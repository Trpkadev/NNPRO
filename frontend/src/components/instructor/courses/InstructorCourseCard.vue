<script setup lang="ts">
defineProps<{
  course: CourseResponseDto
}>()

const emit = defineEmits<{
  openEditor: [courseId: number]
  edit: [course: CourseResponseDto]
  delete: [course: CourseResponseDto]
}>()

const { t } = useI18n()
</script>

<template>
  <div
    class="p-5 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 flex flex-col justify-between gap-4 hover:border-primary/50 transition-colors shadow-xs"
  >
    <div class="space-y-2">
      <div class="flex items-start justify-between gap-2">
        <h3 class="font-bold text-base text-surface-900 dark:text-surface-0 line-clamp-1">
          {{ course.title }}
        </h3>
      </div>

      <p class="text-sm text-surface-600 dark:text-surface-400 line-clamp-3">
        {{ course.description }}
      </p>

      <p class="text-xs text-surface-500">
        {{
          t('instructor.courseStats', {
            sections: course.sectionsCount,
            lessons: course.lessonsCount,
            students: course.enrolledStudentsCount,
          })
        }}
      </p>
    </div>

    <div
      class="flex items-center justify-between gap-2 pt-3 border-t border-surface-100 dark:border-surface-800"
    >
      <Button
        :label="t('instructor.openEditor')"
        icon="oi oi-cog"
        size="small"
        class="flex-1"
        @click="emit('openEditor', course.id)"
      />
      <Button
        icon="oi oi-pencil"
        severity="secondary"
        text
        rounded
        size="small"
        :aria-label="t('instructor.editCourse')"
        @click="emit('edit', course)"
      />
      <Button
        icon="oi oi-trash"
        severity="danger"
        text
        rounded
        size="small"
        :aria-label="t('common.delete')"
        @click="emit('delete', course)"
      />
    </div>
  </div>
</template>
