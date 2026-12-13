<script setup lang="ts">
const props = defineProps<{
  question: QuestionEditorResponseDto
}>()

const { t } = useI18n()

const {
  data: optionsResponse,
  isLoading,
  isError,
  error,
} = useQuestionOptionsEditorQuery(
  computed(() => props.question.id),
  { Page: 1, PageSize: 50 },
)

const createOptionMutation = useCreateAnswerOptionMutation()
const updateOptionMutation = useUpdateAnswerOptionMutation()
const deleteOptionMutation = useDeleteAnswerOptionMutation()

const options = computed(() => optionsResponse.value?.data ?? [])

const isMultipleChoice = computed(() => props.question.type === QuestionTypes.MultipleChoice)
const isTrueFalse = computed(() => props.question.type === QuestionTypes.TrueFalse)

const isSaving = ref(false)
const isAddingOption = ref(false)
const deletingOptionId = ref<number | null>(null)
const errorMessage = ref<string | null>(null)

const isBusy = computed(
  () =>
    isSaving.value ||
    isAddingOption.value ||
    createOptionMutation.isPending.value ||
    updateOptionMutation.isPending.value ||
    deleteOptionMutation.isPending.value,
)

// Pevné hodnoty pro typ True/False
const trueFalseAnswers = ['TRUE', 'FALSE']

const hasUnexpectedOptions = computed(() => {
  if (!isTrueFalse.value) return false

  const texts = options.value.map((option) => option.text.trim())

  return (
    texts.some((text) => !trueFalseAnswers.includes(text)) || new Set(texts).size !== texts.length
  )
})

const isTrueFalseReady = computed(
  () =>
    options.value.length === 2 &&
    !hasUnexpectedOptions.value &&
    trueFalseAnswers.every((text) => options.value.some((option) => option.text.trim() === text)),
)

function optionLabel(option: AnswerOptionEditorResponseDto) {
  if (isTrueFalse.value) {
    if (option.text === 'TRUE') {
      return t('common.yes')
    }

    if (option.text === 'FALSE') {
      return t('common.no')
    }
  }

  return option.text
}

async function updateCorrect(option: AnswerOptionEditorResponseDto, isCorrect: boolean) {
  await updateOptionMutation.mutateAsync({
    questionId: props.question.id,
    optionId: option.id,
    payload: {
      text: option.text,
      imageId: option.imageId,
      isCorrect,
    },
  })
}

// Výběr správné odpovědi
async function handleToggleCorrect(option: AnswerOptionEditorResponseDto) {
  if (isBusy.value) return
  if (isTrueFalse.value && !isTrueFalseReady.value) return

  errorMessage.value = null
  isSaving.value = true

  try {
    if (isMultipleChoice.value) {
      // Více správných odpovědí je povoleno
      await updateCorrect(option, !option.isCorrect)
    } else {
      // SingleChoice a TrueFalse: pouze jedna správná odpověď

      // Nejprve odznačíme ostatní správné odpovědi
      for (const other of options.value) {
        if (other.id !== option.id && other.isCorrect) {
          await updateCorrect(other, false)
        }
      }

      // Pokud vybraná odpověď ještě není správná, označíme ji
      if (!option.isCorrect) {
        await updateCorrect(option, true)
      }
    }
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err, t('instructor.quizLockedByAttemptsError'))
  } finally {
    isSaving.value = false
  }
}

async function handleClearOptionImage(option: AnswerOptionEditorResponseDto) {
  if (isBusy.value || isTrueFalse.value) return

  errorMessage.value = null
  isSaving.value = true

  try {
    await updateOptionMutation.mutateAsync({
      questionId: props.question.id,
      optionId: option.id,
      payload: {
        text: option.text,
        imageId: null,
        isCorrect: option.isCorrect,
      },
    })
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err, t('instructor.quizLockedByAttemptsError'))
  } finally {
    isSaving.value = false
  }
}

// Vytvoření pevné dvojice TRUE/FALSE
async function handlePrepareTrueFalse() {
  if (isBusy.value || !isTrueFalse.value || hasUnexpectedOptions.value) return

  errorMessage.value = null
  isSaving.value = true

  try {
    for (const text of trueFalseAnswers) {
      const exists = options.value.some((option) => option.text.trim() === text)

      if (!exists) {
        await createOptionMutation.mutateAsync({
          questionId: props.question.id,
          payload: {
            text,
            imageId: null,
            isCorrect: false,
          },
        })
      }
    }
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err, t('instructor.quizLockedByAttemptsError'))
  } finally {
    isSaving.value = false
  }
}

async function handleDeleteOption(optionId: number) {
  if (isBusy.value) return

  errorMessage.value = null
  deletingOptionId.value = optionId

  try {
    await deleteOptionMutation.mutateAsync({
      questionId: props.question.id,
      optionId,
    })
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err, t('instructor.quizLockedByAttemptsError'))
  } finally {
    deletingOptionId.value = null
  }
}
</script>

<template>
  <div class="pt-3 border-t border-surface-100 dark:border-surface-800 space-y-2.5">
    <p class="text-xs font-semibold text-surface-500">
      {{ t('instructor.optionsTitle') }}
    </p>

    <Message v-if="errorMessage" severity="error" :closable="false">
      {{ errorMessage }}
    </Message>

    <Message v-if="isError" severity="error" :closable="false">
      {{ getApiErrorMessage(error) }}
    </Message>

    <div v-if="isLoading" class="space-y-1.5">
      <Skeleton v-for="n in 2" :key="n" height="2.25rem" class="rounded-lg" />
    </div>

    <template v-else-if="!isError">
      <!-- Nastavení pevné dvojice TRUE/FALSE -->
      <div v-if="isTrueFalse && !isTrueFalseReady" class="space-y-2">
        <Message v-if="hasUnexpectedOptions" severity="warn" :closable="false">
          {{ t('instructor.trueFalseInvalidOptions') }}
        </Message>

        <Button
          v-else
          :label="t('instructor.prepareTrueFalse')"
          icon="oi oi-check"
          severity="secondary"
          outlined
          size="small"
          :loading="isBusy"
          :disabled="isBusy"
          @click="handlePrepareTrueFalse"
        />
      </div>

      <!-- Seznam odpovědí -->
      <div class="space-y-1.5">
        <QuestionOptionRow
          v-for="opt in options"
          :key="opt.id"
          :option="opt"
          :label="optionLabel(opt)"
          :is-true-false="isTrueFalse"
          :is-true-false-ready="isTrueFalseReady"
          :is-busy="isBusy"
          :is-deleting="deletingOptionId === opt.id"
          @toggle-correct="handleToggleCorrect"
          @clear-image="handleClearOptionImage"
          @delete="handleDeleteOption"
        />
      </div>

      <!-- Přidávání jen pro SingleChoice a MultipleChoice -->
      <QuestionOptionAddForm
        v-if="!isTrueFalse"
        :question-id="question.id"
        :is-multiple-choice="isMultipleChoice"
        :disabled="isBusy"
        @error="errorMessage = $event"
        @update:busy="isAddingOption = $event"
      />
    </template>
  </div>
</template>
