<script setup lang="ts">
defineProps<{
  title: string
  attemptId: number
  passingThresholdPercent: number
  remainingSeconds: number | null
  submitting: boolean
}>()

const emit = defineEmits<{
  submit: []
}>()

const { t } = useI18n()

function formatTime(seconds: number): string {
  const mins = Math.floor(seconds / 60)
  const secs = seconds % 60
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`
}
</script>

<template>
  <div
    class="sticky top-18 z-20 p-4 rounded-2xl bg-surface-0/95 dark:bg-surface-900/95 backdrop-blur border border-surface-200 dark:border-surface-800 flex flex-wrap items-center justify-between gap-4 shadow-sm"
  >
    <div class="space-y-0.5">
      <h2 class="font-bold text-base">{{ title }}</h2>
      <p class="text-xs text-surface-500">
        {{ t('quizzes.attemptNumber', { id: attemptId }) }} &bull;
        {{ t('quizzes.passingThreshold', { percent: passingThresholdPercent }) }}
      </p>
    </div>

    <div class="flex items-center gap-3">
      <div
        v-if="remainingSeconds !== null"
        class="px-3.5 py-1.5 rounded-xl font-mono text-sm font-bold flex items-center gap-2"
        :class="
          remainingSeconds <= 30
            ? 'bg-red-500/15 text-red-600 dark:text-red-400 animate-pulse'
            : 'bg-surface-100 dark:bg-surface-800 text-surface-800 dark:text-surface-100'
        "
      >
        <i class="oi oi-clock" />
        <span>{{ formatTime(remainingSeconds) }}</span>
      </div>

      <Button
        data-testid="quiz-submit"
        :label="t('quizzes.submitQuiz')"
        icon="oi oi-check"
        size="small"
        :loading="submitting"
        :disabled="submitting"
        @click="emit('submit')"
      />
    </div>
  </div>
</template>
