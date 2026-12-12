<script setup lang="ts">
defineProps<{
  attempt: QuizAttemptDetailResponseDto
}>()

const emit = defineEmits<{
  back: []
}>()

const { t } = useI18n()

function selectedTexts(question: QuizAttemptQuestionResultDto): string[] {
  const selected = new Set(question.selectedOptionIds ?? [])
  return question.options.filter((option) => selected.has(option.id)).map((option) => option.text)
}
</script>

<template>
  <div data-testid="quiz-result" class="space-y-6">
    <!-- Souhrn výsledku pokusu -->
    <div
      class="p-6 rounded-2xl border flex flex-col sm:flex-row sm:items-center justify-between gap-4"
      :class="
        attempt.isPassed
          ? 'border-emerald-500/40 bg-emerald-500/10'
          : 'border-red-500/40 bg-red-500/10'
      "
    >
      <div class="space-y-1">
        <div class="flex items-center gap-2">
          <Tag
            :value="attempt.isPassed ? t('quizzes.passed') : t('quizzes.failed')"
            :severity="attempt.isPassed ? 'success' : 'danger'"
          />
        </div>
        <h2 class="text-xl font-bold">{{ t('quizzes.feedbackTitle') }}</h2>
        <p class="text-sm text-surface-600 dark:text-surface-300">
          {{ attempt.quizTitle }} ·
          {{
            t('quizzes.passingThreshold', {
              percent: attempt.passingThresholdPercent,
            })
          }}
        </p>
      </div>

      <div class="text-left sm:text-right">
        <span class="text-xs uppercase tracking-wider text-surface-500 block">
          {{ t('quizzes.score') }}
        </span>
        <span
          class="text-3xl font-extrabold"
          :class="
            attempt.isPassed
              ? 'text-emerald-600 dark:text-emerald-400'
              : 'text-red-600 dark:text-red-400'
          "
        >
          {{ Math.round(attempt.scorePercent * 10) / 10 }} %
        </span>
      </div>
    </div>

    <!-- Přehled odpovědí studenta u jednotlivých otázek -->
    <div class="space-y-3">
      <div
        v-for="(question, idx) in attempt.questions"
        :key="question.id"
        class="p-4 rounded-2xl border border-surface-200 dark:border-surface-800 bg-surface-0 dark:bg-surface-900 space-y-2"
      >
        <div class="flex items-center justify-between gap-2">
          <span class="text-xs font-bold text-primary">#{{ idx + 1 }}</span>
          <div class="flex items-center gap-2">
            <Tag
              :value="
                t('quizzes.pointsAwarded', {
                  awarded: question.awardedPoints,
                  total: question.points,
                })
              "
              :severity="question.isFullyCorrect ? 'success' : 'secondary'"
              class="text-xs"
            />
          </div>
        </div>

        <div class="text-sm font-medium" v-html="sanitizeHtml(question.text)" />

        <div class="pt-2 border-t border-surface-100 dark:border-surface-800 text-xs space-y-1">
          <span class="font-semibold text-surface-500">{{ t('quizzes.yourAnswer') }}:</span>
          <div v-if="selectedTexts(question).length > 0" class="flex flex-wrap gap-1.5">
            <span
              v-for="(ans, i) in selectedTexts(question)"
              :key="i"
              class="px-2.5 py-1 rounded-lg bg-surface-100 dark:bg-surface-800 text-surface-800 dark:text-surface-200"
              v-html="sanitizeHtml(ans)"
            />
          </div>
          <p v-else class="italic text-surface-400">
            {{ t('quizzes.noAnswerSelected') }}
          </p>
        </div>
      </div>
    </div>

    <div>
      <Button
        :label="t('quizzes.backToQuizOverview')"
        icon="oi oi-arrow-left"
        severity="secondary"
        outlined
        @click="emit('back')"
      />
    </div>
  </div>
</template>
