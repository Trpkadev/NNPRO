<script setup lang="ts">
const props = defineProps<{
  quizId: number
  attemptId: number
}>()

const emit = defineEmits<{
  back: []
}>()

const { t } = useI18n()

const {
  data: viewedAttempt,
  isLoading,
  isError,
  error,
} = useQuizAttemptDetailQuery(
  computed(() => props.attemptId),
  computed(() => props.attemptId > 0),
)

const showFallbackBackButton = computed(
  () =>
    isError.value ||
    !viewedAttempt.value ||
    !viewedAttempt.value.submittedAtUtc ||
    viewedAttempt.value.quizId !== props.quizId,
)
</script>

<template>
  <div class="space-y-4">
    <div v-if="isLoading" class="space-y-3">
      <Skeleton height="8rem" class="rounded-2xl" />
      <Skeleton height="6rem" class="rounded-2xl" />
    </div>

    <Message v-else-if="isError" severity="error" :closable="false">
      {{ getApiErrorMessage(error) }}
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
      @back="emit('back')"
    />

    <Message v-else severity="info" :closable="false">
      {{ t('quizzes.inProgress') }}
    </Message>

    <Button
      v-if="showFallbackBackButton"
      :label="t('quizzes.backToQuizOverview')"
      icon="oi oi-arrow-left"
      severity="secondary"
      outlined
      @click="emit('back')"
    />
  </div>
</template>
