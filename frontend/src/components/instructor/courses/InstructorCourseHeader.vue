<script setup lang="ts">
const activeTab = defineModel<'curriculum' | 'students' | 'instructors'>('activeTab', {
  required: true,
})

defineProps<{
  course: Pick<CourseDetailResponseDto, 'title' | 'description'>
}>()

const emit = defineEmits<{
  addSection: []
}>()

const { t } = useI18n()
</script>

<template>
  <div
    class="p-6 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 space-y-4"
  >
    <div>
      <h2 class="text-2xl font-bold">{{ course.title }}</h2>
      <p class="text-sm text-surface-600 dark:text-surface-400 mt-1">
        {{ course.description }}
      </p>
    </div>

    <!-- Záložky -->
    <div
      class="flex flex-wrap items-center justify-between gap-3 pt-4 border-t border-surface-100 dark:border-surface-800"
    >
      <div class="flex flex-wrap items-center gap-2">
        <Button
          :label="t('instructor.tabCurriculum')"
          icon="oi oi-list"
          size="small"
          :severity="activeTab === 'curriculum' ? 'primary' : 'secondary'"
          :outlined="activeTab !== 'curriculum'"
          @click="activeTab = 'curriculum'"
        />

        <Button
          :label="t('instructor.tabStudents')"
          icon="oi oi-users"
          size="small"
          :severity="activeTab === 'students' ? 'primary' : 'secondary'"
          :outlined="activeTab !== 'students'"
          @click="activeTab = 'students'"
        />

        <Button
          :label="t('instructor.tabInstructors')"
          icon="oi oi-briefcase"
          size="small"
          :severity="activeTab === 'instructors' ? 'primary' : 'secondary'"
          :outlined="activeTab !== 'instructors'"
          @click="activeTab = 'instructors'"
        />
      </div>

      <Button
        v-if="activeTab === 'curriculum'"
        :label="t('instructor.addSection')"
        icon="oi oi-plus"
        size="small"
        @click="emit('addSection')"
      />
    </div>
  </div>
</template>
