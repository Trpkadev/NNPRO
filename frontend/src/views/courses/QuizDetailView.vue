<script setup lang="ts">
const { t } = useI18n()
const route = useRoute()
const router = useRouter()
const authStore = useAuthStore()
const queryClient = useQueryClient()

const courseId = computed(() => parsePositiveId(route.params.courseId))
const quizId = computed(() => parsePositiveId(route.params.quizId))
const validIds = computed(() => courseId.value > 0 && quizId.value > 0)

// Kvíz mohou spustit studenti, lektoři i administrátoři.
// Oprávnění ke konkrétnímu kurzu kontroluje backend.
const attemptEnabled = computed(
  () => validIds.value && (authStore.isStudent || authStore.isInstructor || authStore.isAdmin),
)

const {
  data: quiz,
  isLoading: quizLoading,
  isFetching: quizFetching,
  isError: quizError,
  error: quizErrorObj,
  refetch: refetchQuiz,
} = useQuizDetailQuery(quizId, validIds)

const attemptsPage = ref(1)

const {
  data: myAttemptsResponse,
  isLoading: attemptsLoading,
  isFetching: attemptsFetching,
  isError: attemptsError,
  error: attemptsErrorObj,
  refetch: refetchAttempts,
} = useMyQuizAttemptsQuery(
  quizId,
  computed(() => ({
    Page: attemptsPage.value,
    PageSize: 10,
  })),
  attemptEnabled,
)

const isRefreshing = computed(() => quizFetching.value || attemptsFetching.value)

async function handleRefresh() {
  await Promise.all([refetchQuiz(), refetchAttempts()])
}

const startAttemptMutation = useStartQuizAttemptMutation()

const myAttempts = computed(() => myAttemptsResponse.value?.data ?? quiz.value?.myAttempts ?? [])
const attemptsPagination = computed(() => myAttemptsResponse.value?.metadata?.pagination ?? null)

const totalMyAttempts = computed(
  () => attemptsPagination.value?.totalItems ?? myAttempts.value.length,
)

const hasReachedMaxAttempts = computed(() => {
  if (!attemptEnabled.value || !quiz.value?.maxAttempts) return false

  return totalMyAttempts.value >= quiz.value.maxAttempts
})

const canStartQuiz = computed(
  () =>
    attemptEnabled.value &&
    !!quiz.value &&
    !quizLoading.value &&
    !quizError.value &&
    !attemptsLoading.value &&
    !attemptsError.value &&
    !hasReachedMaxAttempts.value,
)

const activeAttemptId = ref<number | null>(null)
const activeAttemptStartedAt = ref<string | null>(null)
const activeQuestions = ref<QuestionWithOptionsResponseDto[]>([])

const viewedAttemptId = ref<number | null>(null)
const lastResult = ref<QuizAttemptDetailResponseDto | null>(null)
const isResumingAttempt = ref(false)
const isStartingAttempt = ref(false)
const startError = ref<string | null>(null)

const {
  data: viewedAttempt,
  isLoading: viewedAttemptLoading,
  isError: viewedAttemptError,
  error: viewedAttemptErrorObj,
} = useQuizAttemptDetailQuery(
  computed(() => viewedAttemptId.value ?? 0),
  computed(() => attemptEnabled.value && viewedAttemptId.value !== null),
)

async function loadAttemptQuestions(): Promise<QuestionWithOptionsResponseDto[]> {
  const response = await quizzesService.getQuestions(quizId.value, {
    Page: 1,
    PageSize: 100,
  })
  return response.data
}

async function handleStartQuiz() {
  if (
    !canStartQuiz.value ||
    isStartingAttempt.value ||
    isResumingAttempt.value ||
    startAttemptMutation.isPending.value
  ) {
    return
  }

  startError.value = null
  lastResult.value = null
  viewedAttemptId.value = null
  isStartingAttempt.value = true

  try {
    const attemptId = await startAttemptMutation.mutateAsync({
      quizId: quizId.value,
    })

    const attempt = await quizzesService.getAttemptById(attemptId)

    if (attempt.quizId !== quizId.value || attempt.submittedAtUtc) {
      startError.value = t('quizzes.resumeUnavailable')
      return
    }

    activeQuestions.value = await loadAttemptQuestions()
    activeAttemptStartedAt.value = attempt.startedAtUtc
    activeAttemptId.value = attempt.id
    await refetchQuiz()
  } catch (err) {
    startError.value = getApiErrorMessage(err)
  } finally {
    isStartingAttempt.value = false
  }
}

async function handleResumeAttempt(attemptId: number) {
  if (
    !attemptEnabled.value ||
    isResumingAttempt.value ||
    !Number.isSafeInteger(attemptId) ||
    attemptId <= 0
  ) {
    return
  }

  startError.value = null
  isResumingAttempt.value = true

  try {
    const attempt = await quizzesService.getAttemptById(attemptId)

    if (attempt.quizId !== quizId.value || attempt.submittedAtUtc) {
      startError.value = t('quizzes.resumeUnavailable')
      return
    }

    viewedAttemptId.value = null
    lastResult.value = null

    activeQuestions.value = await loadAttemptQuestions()
    activeAttemptStartedAt.value = attempt.startedAtUtc
    activeAttemptId.value = attempt.id
  } catch (err) {
    startError.value = getApiErrorMessage(err)
  } finally {
    isResumingAttempt.value = false
  }
}

function handleAttemptCompleted(attempt: QuizAttemptDetailResponseDto) {
  activeAttemptId.value = null
  activeAttemptStartedAt.value = null
  activeQuestions.value = []
  lastResult.value = attempt
  void queryClient.invalidateQueries({ queryKey: queryKeys.quizzes.detail(quizId.value) })
}

function handleViewAttempt(attemptId: number) {
  if (!attemptEnabled.value || !Number.isSafeInteger(attemptId) || attemptId <= 0) {
    return
  }

  lastResult.value = null
  viewedAttemptId.value = attemptId
}

function handleBackToOverview() {
  viewedAttemptId.value = null
  lastResult.value = null
}
</script>

<template>
  <div class="space-y-6">
    <div class="flex items-center justify-between gap-3">
      <Button
        :label="t('lessons.backToCourse')"
        icon="oi oi-arrow-left"
        severity="secondary"
        text
        size="small"
        :disabled="courseId === 0"
        @click="
          router.push({
            name: 'course-detail',
            params: { id: courseId },
          })
        "
      />

      <RefreshButton
        v-if="validIds"
        :loading="isRefreshing"
        @refresh="handleRefresh"
      />
    </div>

    <Message v-if="courseId === 0" severity="error" :closable="false">
      {{ t('courses.courseNotFound') }}
    </Message>

    <Message v-else-if="quizId === 0" severity="error" :closable="false">
      {{ t('quizzes.quizNotFound') }}
    </Message>

    <div v-else-if="quizLoading" class="space-y-4">
      <Skeleton height="8rem" class="rounded-2xl" />
      <Skeleton height="14rem" class="rounded-2xl" />
    </div>

    <Message v-else-if="quizError" severity="error" :closable="false">
      {{ getApiErrorMessage(quizErrorObj) }}
    </Message>

    <template v-else-if="quiz">
      <!-- Aktivní pokus uživatele -->
      <QuizPlayer
        v-if="attemptEnabled && activeAttemptId !== null"
        :quiz="quiz"
        :attempt-id="activeAttemptId"
        :started-at-utc="activeAttemptStartedAt"
        :questions="activeQuestions"
        :key="activeAttemptId"
        @completed="handleAttemptCompleted"
        @cancel="
          activeAttemptId = null;
          activeAttemptStartedAt = null;
          activeQuestions = []
        "
      />

      <!-- Výsledek právě dokončeného pokusu -->
      <QuizResultSummary
        v-else-if="attemptEnabled && lastResult"
        :attempt="lastResult"
        @back="handleBackToOverview"
      />

      <!-- Detail historického pokusu -->
      <div v-else-if="attemptEnabled && viewedAttemptId !== null" class="space-y-4">
        <div v-if="viewedAttemptLoading" class="space-y-3">
          <Skeleton height="8rem" class="rounded-2xl" />
          <Skeleton height="6rem" class="rounded-2xl" />
        </div>

        <Message v-else-if="viewedAttemptError" severity="error" :closable="false">
          {{ getApiErrorMessage(viewedAttemptErrorObj) }}
        </Message>

        <Message
          v-else-if="!viewedAttempt || viewedAttempt.quizId !== quizId"
          severity="error"
          :closable="false"
        >
          {{ t('quizzes.quizNotFound') }}
        </Message>

        <QuizResultSummary
          v-else-if="viewedAttempt.submittedAtUtc"
          :attempt="viewedAttempt"
          @back="handleBackToOverview"
        />

        <Message v-else severity="info" :closable="false">
          {{ t('quizzes.inProgress') }}
        </Message>

        <Button
          v-if="
            viewedAttemptError ||
            !viewedAttempt ||
            !viewedAttempt.submittedAtUtc ||
            viewedAttempt.quizId !== quizId
          "
          :label="t('quizzes.backToQuizOverview')"
          icon="oi oi-arrow-left"
          severity="secondary"
          outlined
          @click="handleBackToOverview"
        />
      </div>

      <!-- Přehled kvízu -->
      <template v-else>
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
                  quiz.timeLimitSeconds
                    ? t('quizzes.timeLimit', {
                        seconds: quiz.timeLimitSeconds,
                      })
                    : t('quizzes.noTimeLimit')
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
              :disabled="!canStartQuiz || isStartingAttempt || isResumingAttempt"
              :loading="startAttemptMutation.isPending.value || attemptsLoading"
              @click="handleStartQuiz"
            />
          </div>
        </div>

        <!-- Pokusy přihlášeného uživatele -->
        <template v-if="attemptEnabled">
          <Message v-if="hasReachedMaxAttempts" severity="warn" :closable="false">
            {{ t('quizzes.maxAttemptsReached') }}
          </Message>

          <Message v-if="attemptsError" severity="error" :closable="false">
            {{ getApiErrorMessage(attemptsErrorObj) }}
          </Message>

          <Message v-if="startError" severity="error" :closable="false">
            {{ startError }}
          </Message>

          <QuizAttemptsTable
            :attempts="myAttempts"
            :pagination="attemptsPagination"
            :loading="attemptsLoading"
            @update:page="attemptsPage = $event"
            @view-attempt="handleViewAttempt"
            @resume-attempt="handleResumeAttempt"
          />
        </template>

        <!-- Odkaz na správu kvízů pro lektory a adminy -->
        <div
          v-if="authStore.isInstructor || authStore.isAdmin"
          class="p-5 rounded-2xl border border-surface-200 dark:border-surface-800 bg-surface-0 dark:bg-surface-900 space-y-3"
        >
          <p class="text-sm text-surface-500">
            {{ t('quizzes.instructorManagementHint') }}
          </p>

          <Button
            :label="t('nav.instructorZone')"
            icon="oi oi-arrow-right"
            severity="secondary"
            outlined
            @click="
              router.push({
                name: 'instructor-dashboard',
              })
            "
          />
        </div>
      </template>
    </template>

    <Message v-else severity="error" :closable="false">
      {{ t('quizzes.quizNotFound') }}
    </Message>
  </div>
</template>
