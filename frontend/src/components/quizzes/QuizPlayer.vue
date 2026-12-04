<script setup lang="ts">
import type {
  AnswerOptionResponseDto,
  QuestionResponseDto,
  QuizAttemptResponseDto,
  QuizResponseDto,
} from '@/types/api'

const props = defineProps<{
  quiz: QuizResponseDto
  attemptId: number
  startedAtUtc: string | null
  questions: QuestionResponseDto[]
}>()

const emit = defineEmits<{
  completed: [
    payload: {
      attempt: QuizAttemptResponseDto
      selectedAnswers: Record<number, number[]>
      optionsByQuestion: Record<number, AnswerOptionResponseDto[]>
    },
  ]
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
        result[id] = answerIds
      }
    }

    return result
  } catch {
    return {}
  }
}

const selectedAnswers = reactive<Record<number, number[]>>(loadSavedAnswers())
const optionsByQuestion = reactive<Record<number, AnswerOptionResponseDto[]>>({})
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

function handleOptionsLoaded(questionId: number, options: AnswerOptionResponseDto[]) {
  optionsByQuestion[questionId] = options
}

async function submitAttempt() {
  if (endAttemptMutation.isPending.value) return

  errorMessage.value = null

  // Odpovědi ve formátu { questionId: [selectedOptionIds] }
  const answersPayload: Record<QuestionResponseDto['id'], AnswerOptionResponseDto['id'][]> =
    Object.fromEntries(props.questions.map((q) => [q.id, selectedAnswers[q.id] ?? []]))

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

    emit('completed', {
      attempt: result,
      selectedAnswers: { ...selectedAnswers },
      optionsByQuestion: { ...optionsByQuestion },
    })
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
  <div class="space-y-6">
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
        @options-loaded="handleOptionsLoaded"
      />
    </div>

    <div class="flex justify-end pt-2">
      <Button
        :label="t('quizzes.submitQuiz')"
        icon="oi oi-check-circle"
        :loading="endAttemptMutation.isPending.value"
        :disabled="endAttemptMutation.isPending.value"
        @click="submitAttempt"
      />
    </div>
  </div>
</template>
