<script setup lang="ts">
defineProps<{
  quiz: Pick<
    QuizResponseDto,
    'title' | 'passingThresholdPercent' | 'maxAttempts' | 'timeLimitSeconds' | 'sectionTitle'
  >
  attemptEnabled: boolean
  canStartQuiz: boolean
  startDisabled: boolean
  startLoading: boolean
}>()

const emit = defineEmits<{
  start: []
}>()

const { t, locale } = useI18n()

function formatTime(seconds: number): string {
  const minutes = Math.floor(seconds / 60)
  const remainingSeconds = seconds % 60
  const language = locale.value.startsWith('cs') ? 'cs' : 'en'

  const minuteLabel =
    language === 'cs'
      ? minutes === 1
        ? 'minuta'
        : minutes >= 2 && minutes <= 4
          ? 'minuty'
          : 'minut'
      : minutes === 1
        ? 'minute'
        : 'minutes'

  const secondLabel =
    language === 'cs'
      ? remainingSeconds === 1
        ? 'sekunda'
        : remainingSeconds >= 2 && remainingSeconds <= 4
          ? 'sekundy'
          : 'sekund'
      : remainingSeconds === 1
        ? 'second'
        : 'seconds'

  return `${minutes} ${minuteLabel} ${language === 'cs' ? 'a' : 'and'} ${remainingSeconds} ${secondLabel}`
}
</script>

<template>
  <div
    class="p-6 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 flex flex-col sm:flex-row sm:items-center justify-between gap-4 shadow-xs"
  >
    <div class="space-y-2">
      <div class="flex flex-wrap items-center gap-2">
        <Tag
          :value="
            t('quizzes.passingThreshold', {
              percent: quiz.passingThresholdPercent,
            })
          "
          severity="warn"
        />

        <Tag
          :value="
            quiz.maxAttempts
              ? t('quizzes.maxAttempts', {
                  count: quiz.maxAttempts,
                })
              : t('quizzes.unlimitedAttempts')
          "
          severity="secondary"
        />

        <Tag
          :value="
            quiz.timeLimitSeconds ? formatTime(quiz.timeLimitSeconds) : t('quizzes.noTimeLimit')
          "
          severity="info"
        />
      </div>

      <h1 data-testid="quiz-title" class="text-2xl font-bold">
        {{ quiz.title }}
      </h1>

      <p v-if="quiz.sectionTitle" class="text-xs text-surface-500">
        {{ quiz.sectionTitle }}
      </p>
    </div>

    <!-- Spuštění kvízu pro povolené role -->
    <div v-if="attemptEnabled" class="shrink-0">
      <Button
        data-testid="quiz-start"
        :label="t('quizzes.startQuiz')"
        icon="oi oi-play"
        :disabled="!canStartQuiz || startDisabled"
        :loading="startLoading"
        @click="emit('start')"
      />
    </div>
  </div>
</template>
