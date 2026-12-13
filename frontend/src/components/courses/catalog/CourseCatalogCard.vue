<script setup lang="ts">
defineProps<{
  course: CourseThumbnailResponseDto
  canEnrollAsStudent: boolean
}>()

const emit = defineEmits<{
  open: [courseId: number]
  requestEnroll: [course: { id: number; title: string; needsAccessKey: boolean }]
}>()

const { t } = useI18n()
</script>

<template>
  <div
    :data-testid="`catalog-course-card-${course.id}`"
    class="p-5 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 flex flex-col justify-between gap-4 hover:border-primary/50 transition-colors shadow-xs"
  >
    <div class="space-y-2">
      <div class="flex items-start justify-between gap-2">
        <h3 class="font-bold text-base text-surface-900 dark:text-surface-0 line-clamp-1">
          {{ course.title }}
        </h3>
        <Tag
          v-if="course.isEnrolled"
          :value="t('courses.enrolledBadge')"
          severity="success"
          class="shrink-0"
        />
      </div>

      <div class="flex items-center gap-2">
        <Tag
          :value="
            course.needsAccessKey ? t('courses.requiresAccessKey') : t('courses.publicCourse')
          "
          :severity="course.needsAccessKey ? 'warn' : 'secondary'"
          class="text-xs"
        />
      </div>

      <p class="text-sm text-surface-600 dark:text-surface-400 line-clamp-3">
        {{ course.shortDescription }}
      </p>
    </div>

    <div class="flex items-center gap-2 pt-3 border-t border-surface-100 dark:border-surface-800">
      <Button
        :data-testid="`catalog-course-open-${course.id}`"
        :label="t('courses.openCourse')"
        icon="oi oi-eye"
        severity="secondary"
        outlined
        size="small"
        class="flex-1"
        @click="emit('open', course.id)"
      />
      <Button
        v-if="canEnrollAsStudent && !course.isEnrolled"
        :data-testid="`catalog-course-enroll-${course.id}`"
        :label="t('courses.enrollBtn')"
        icon="oi oi-plus"
        size="small"
        class="flex-1"
        @click="
          emit('requestEnroll', {
            id: course.id,
            title: course.title,
            needsAccessKey: course.needsAccessKey,
          })
        "
      />
    </div>
  </div>
</template>
