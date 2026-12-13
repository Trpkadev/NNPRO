<script setup lang="ts">
defineProps<{
  quizzes: QuizSummaryResponseDto[]
}>()

const emit = defineEmits<{
  manageQuestions: [quiz: QuizSummaryResponseDto]
  viewAttempts: [quiz: QuizSummaryResponseDto]
  edit: [quiz: QuizSummaryResponseDto]
  delete: [quiz: QuizSummaryResponseDto]
}>()

const { t } = useI18n()
</script>

<template>
  <div class="space-y-2 pt-2">
    <p class="text-xs font-semibold uppercase tracking-wider text-surface-400">
      {{ t('quizzes.quizzes') }}
    </p>

    <p v-if="quizzes.length === 0" class="text-xs text-surface-500 italic">
      {{ t('quizzes.noQuizzes') }}
    </p>

    <div v-else class="space-y-2">
      <div
        v-for="quiz in quizzes"
        :key="quiz.id"
        class="px-3.5 py-2.5 rounded-xl border border-amber-500/30 bg-amber-500/5 flex flex-wrap items-center justify-between gap-2"
      >
        <div class="flex items-center gap-2.5">
          <i class="oi oi-question-circle text-amber-500" />
          <span class="text-sm font-semibold">{{ quiz.title }}</span>
          <Tag :value="`${quiz.passingThresholdPercent} %`" severity="warn" class="text-xs" />
        </div>

        <div class="flex flex-wrap items-center gap-1.5">
          <Button
            :label="t('instructor.manageQuestions')"
            icon="oi oi-list"
            size="small"
            severity="secondary"
            outlined
            @click="emit('manageQuestions', quiz)"
          />
          <Button
            :label="t('instructor.viewAllAttempts')"
            icon="oi oi-chart-bar"
            size="small"
            severity="secondary"
            outlined
            @click="emit('viewAttempts', quiz)"
          />
          <Button
            icon="oi oi-pencil"
            severity="secondary"
            text
            rounded
            size="small"
            :aria-label="t('instructor.editQuiz')"
            @click="emit('edit', quiz)"
          />
          <Button
            icon="oi oi-trash"
            severity="danger"
            text
            rounded
            size="small"
            :aria-label="t('common.delete')"
            @click="emit('delete', quiz)"
          />
        </div>
      </div>
    </div>
  </div>
</template>
