<script setup lang="ts">
import { getApiErrorMessage } from '@/services/api'
import { QuestionTypes } from '@/types/api'
import type { AnswerOptionEditorResponseDto, QuestionResponseDto } from '@/types/api'

const props = defineProps<{
  question: QuestionResponseDto
}>()

const { t } = useI18n()

const {
  data: optionsResponse,
  isLoading,
  isError,
  error,
  refetch,
} = useQuestionOptionsEditorQuery(
  computed(() => props.question.id),
  { Page: 1, PageSize: 50 },
)

const createOptionMutation = useCreateAnswerOptionMutation()
const updateOptionMutation = useUpdateAnswerOptionMutation()
const deleteOptionMutation = useDeleteAnswerOptionMutation()

const options = computed(() => optionsResponse.value?.data ?? [])

const isSingleChoice = computed(() => props.question.type === QuestionTypes.SingleChoice)

const isMultipleChoice = computed(() => props.question.type === QuestionTypes.MultipleChoice)

const isTrueFalse = computed(() => props.question.type === QuestionTypes.TrueFalse)

const newText = ref('')
const newImageUrl = ref('')
const newIsCorrect = ref(false)

const isSaving = ref(false)
const deletingOptionId = ref<number | null>(null)
const errorMessage = ref<string | null>(null)

const isBusy = computed(
  () =>
    isSaving.value ||
    createOptionMutation.isPending.value ||
    updateOptionMutation.isPending.value ||
    deleteOptionMutation.isPending.value,
)

// Pevné odpovědi pro typ Ano/Ne
const trueFalseAnswers = ['Ano', 'Ne']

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
  if (isTrueFalse.value && option.text === 'Ano') {
    return t('common.yes')
  }

  if (isTrueFalse.value && option.text === 'Ne') {
    return t('common.no')
  }

  return option.text
}

async function updateCorrect(option: AnswerOptionEditorResponseDto, isCorrect: boolean) {
  await updateOptionMutation.mutateAsync({
    questionId: props.question.id,
    optionId: option.id,
    payload: {
      text: option.text,
      imageUrl: option.imageUrl,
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
    errorMessage.value = getApiErrorMessage(err)
  } finally {
    await refetch()
    isSaving.value = false
  }
}

// Přidání běžné možnosti odpovědi
async function handleAddOption() {
  if (isBusy.value || isTrueFalse.value) return

  errorMessage.value = null

  if (!newText.value.trim()) {
    errorMessage.value = t('validation.required')
    return
  }

  isSaving.value = true

  try {
    await createOptionMutation.mutateAsync({
      questionId: props.question.id,
      payload: {
        text: newText.value.trim(),
        imageUrl: newImageUrl.value.trim() || null,
        // U SingleChoice vybereme správnou odpověď až po přidání
        isCorrect: isMultipleChoice.value && newIsCorrect.value,
      },
    })

    newText.value = ''
    newImageUrl.value = ''
    newIsCorrect.value = false
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err)
  } finally {
    await refetch()
    isSaving.value = false
  }
}

// Vytvoření pevné dvojice Ano/Ne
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
            imageUrl: null,
            isCorrect: false,
          },
        })
      }
    }
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err)
  } finally {
    await refetch()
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
    errorMessage.value = getApiErrorMessage(err)
  } finally {
    await refetch()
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
      <!-- Nastavení pevné dvojice Ano/Ne -->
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
        <div
          v-for="opt in options"
          :key="opt.id"
          class="px-3 py-2 rounded-xl border flex items-center justify-between gap-2 text-xs"
          :class="
            opt.isCorrect
              ? 'border-emerald-500/40 bg-emerald-500/10'
              : 'border-surface-200 dark:border-surface-800'
          "
        >
          <div class="flex items-center gap-2 min-w-0">
            <button
              type="button"
              class="px-2 py-0.5 rounded-md font-semibold transition-colors cursor-pointer"
              :class="
                opt.isCorrect
                  ? 'bg-emerald-600 text-white'
                  : 'bg-surface-200 dark:bg-surface-700 text-surface-700 dark:text-surface-200'
              "
              :disabled="isBusy || (isTrueFalse && !isTrueFalseReady)"
              @click="handleToggleCorrect(opt)"
            >
              {{
                opt.isCorrect
                  ? '✓ ' + t('instructor.optionIsCorrect')
                  : t('instructor.optionIsCorrect')
              }}
            </button>

            <span class="truncate font-medium">
              {{ optionLabel(opt) }}
            </span>

            <span v-if="opt.imageUrl && !isTrueFalse" class="text-surface-400 truncate">
              ({{ opt.imageUrl }})
            </span>
          </div>

          <!-- U správně nastaveného Ano/Ne se odpovědi nemažou -->
          <Button
            v-if="!isTrueFalse || !isTrueFalseReady"
            icon="oi oi-trash"
            severity="danger"
            text
            rounded
            size="small"
            :aria-label="t('common.delete')"
            :loading="deletingOptionId === opt.id"
            :disabled="isBusy"
            @click="handleDeleteOption(opt.id)"
          />
        </div>
      </div>

      <!-- Přidávání jen pro SingleChoice a MultipleChoice -->
      <form
        v-if="!isTrueFalse"
        class="flex flex-wrap items-center gap-2 pt-1"
        @submit.prevent="handleAddOption"
      >
        <InputText
          v-model="newText"
          :placeholder="t('instructor.optionTextPlaceholder')"
          :aria-label="t('instructor.optionTextPlaceholder')"
          size="small"
          class="flex-1 min-w-40"
          :disabled="isBusy"
        />

        <InputText
          v-model="newImageUrl"
          :placeholder="t('instructor.optionImagePlaceholder')"
          :aria-label="t('instructor.optionImagePlaceholder')"
          size="small"
          class="w-40"
          :disabled="isBusy"
        />

        <label
          v-if="isMultipleChoice"
          class="flex items-center gap-1.5 text-xs cursor-pointer select-none px-2"
        >
          <Checkbox v-model="newIsCorrect" binary :disabled="isBusy" />
          <span>{{ t('instructor.optionIsCorrect') }}</span>
        </label>

        <Button
          type="submit"
          :label="t('instructor.addOption')"
          icon="oi oi-plus"
          size="small"
          severity="secondary"
          outlined
          :loading="isBusy"
          :disabled="isBusy || !newText.trim()"
        />
      </form>
    </template>
  </div>
</template>
