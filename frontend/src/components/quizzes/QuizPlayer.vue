<script setup lang="ts">
const props = defineProps<{
  quiz: Pick<QuizResponseDto, 'id' | 'title' | 'passingThresholdPercent' | 'timeLimitSeconds'>
  attemptId: number
  startedAtUtc: string | null
  questions: QuestionWithOptionsResponseDto[]
}>()

const emit = defineEmits<{
  completed: [attempt: QuizAttemptDetailResponseDto]
  cancel: []
}>()

const { t } = useI18n()
const toast = useToast()
const endAttemptMutation = useEndQuizAttemptMutation()

const storageKey = computed(() => `quiz-attempt-${props.attemptId}`)

function loadSavedAnswers(): Record<number, number[]> {
  try {
    const saved = localStorage.getItem(storageKey.value)
    if (!saved) return {}

    const parsed: unknown = JSON.parse(saved)

    if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
      return {}
    }

    const result: Record<number, number[]> = {}
    const validQuestionIds = new Set(props.questions.map((q) => q.id))

    for (const [questionId, answerIds] of Object.entries(parsed)) {
      const id = Number(questionId)

      if (
        validQuestionIds.has(id) &&
        Array.isArray(answerIds) &&
        answerIds.every((answerId) => Number.isSafeInteger(answerId) && answerId > 0)
      ) {
        // SingleChoice / TrueFalse: nejvýše 1 odpověď
        const question = props.questions.find((item) => item.id === id)
        if (
          question &&
          (question.type === QuestionTypes.SingleChoice ||
            question.type === QuestionTypes.TrueFalse)
        ) {
          result[id] = answerIds.slice(0, 1)
        } else {
          result[id] = answerIds
        }
      }
    }

    return result
  } catch {
    return {}
  }
}

const selectedAnswers = reactive<Record<number, number[]>>(loadSavedAnswers())
const errorMessage = ref<string | null>(null)

watch(
  selectedAnswers,
  () => {
    try {
      localStorage.setItem(storageKey.value, JSON.stringify(selectedAnswers))
    } catch {
      // Ukládání v prohlížeči nemusí být dostupné.
    }
  },
  { deep: true },
)

// Backend vrací čas zahájení v UTC.
// Pokud datum neobsahuje časovou zónu, doplníme Z.
function parseStartedAtUtc(value: string | null): number | null {
  if (!value) return null

  const normalized = /(?:Z|[+-]\d{2}:\d{2})$/i.test(value) ? value : `${value}Z`

  const timestamp = Date.parse(normalized)

  return Number.isFinite(timestamp) ? timestamp : null
}

const deadlineTimestampMs = computed<number | null>(() => {
  const limit = props.quiz.timeLimitSeconds

  if (!limit || limit <= 0) return null

  const startedAt = parseStartedAtUtc(props.startedAtUtc)

  if (startedAt === null) return null

  return startedAt + limit * 1000
})

const remainingSeconds = ref<number | null>(
  deadlineTimestampMs.value === null
    ? null
    : Math.max(0, Math.ceil((deadlineTimestampMs.value - Date.now()) / 1000)),
)

function formatTime(seconds: number): string {
  const mins = Math.floor(seconds / 60)
  const secs = seconds % 60
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`
}

async function submitAttempt() {
  if (endAttemptMutation.isPending.value) return

  errorMessage.value = null

  const answersPayload: Record<number, number[]> = Object.fromEntries(
    props.questions.map((q) => {
      const selected = selectedAnswers[q.id] ?? []
      if (
        q.type === QuestionTypes.SingleChoice ||
        q.type === QuestionTypes.TrueFalse
      ) {
        return [q.id, selected.slice(0, 1)]
      }
      return [q.id, selected]
    }),
  )

  try {
    const result = await endAttemptMutation.mutateAsync({
      attemptId: props.attemptId,
      answersJson: JSON.stringify(answersPayload),
    })

    try {
      localStorage.removeItem(storageKey.value)
    } catch {
      // Pokud úložiště není dostupné, pokračujeme.
    }

    emit('completed', result)
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err)
  }
}

const { pause: pauseTimer, resume: resumeTimer } = useIntervalFn(
  () => {
    const deadline = deadlineTimestampMs.value

    if (deadline === null) {
      remainingSeconds.value = null
      return
    }

    const diffSeconds = Math.max(0, Math.ceil((deadline - Date.now()) / 1000))
    remainingSeconds.value = diffSeconds

    if (diffSeconds <= 0) {
      pauseTimer()

      toast.add({
        severity: 'warn',
        summary: t('quizzes.timeExpiredAutoSubmit'),
        life: 4000,
      })

      void submitAttempt()
    }
  },
  250,
  { immediate: false },
)

// Časovač se aktivuje až po získání platného času zahájení.
watch(
  deadlineTimestampMs,
  (deadline) => {
    pauseTimer()

    if (deadline === null) {
      remainingSeconds.value = null
      return
    }

    remainingSeconds.value = Math.max(0, Math.ceil((deadline - Date.now()) / 1000))
    resumeTimer()
  },
  { immediate: true },
)
</script>

<template>
  <div data-testid="quiz-player" class="space-y-6">
    <!-- Horní lišta s časovačem a stavem odpovědí -->
    <div
      class="sticky top-18 z-20 p-4 rounded-2xl bg-surface-0/95 dark:bg-surface-900/95 backdrop-blur border border-surface-200 dark:border-surface-800 flex flex-wrap items-center justify-between gap-4 shadow-sm"
    >
      <div class="space-y-0.5">
        <h2 class="font-bold text-base">{{ quiz.title }}</h2>
        <p class="text-xs text-surface-500">
          {{ t('quizzes.attemptNumber', { id: attemptId }) }} &bull;
          {{ t('quizzes.passingThreshold', { percent: quiz.passingThresholdPercent }) }}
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
          :loading="endAttemptMutation.isPending.value"
          :disabled="endAttemptMutation.isPending.value"
          @click="submitAttempt"
        />
      </div>
    </div>

    <Message v-if="errorMessage" severity="error" :closable="false">
      {{ errorMessage }}
    </Message>

    <!-- Seznam otázek -->
    <div class="space-y-4">
      <QuizQuestionItem
        v-for="(question, idx) in questions"
        :key="question.id"
        :question="question"
        :index="idx"
        :selected-option-ids="selectedAnswers[question.id] ?? []"
        @update:selected-option-ids="selectedAnswers[question.id] = $event"
      />
    </div>

    <div class="flex justify-end pt-2">
      <Button
        data-testid="quiz-submit-bottom"
        :label="t('quizzes.submitQuiz')"
        icon="oi oi-check-circle"
        :loading="endAttemptMutation.isPending.value"
        :disabled="endAttemptMutation.isPending.value"
        @click="submitAttempt"
      />
    </div>
  </div>
</template>
