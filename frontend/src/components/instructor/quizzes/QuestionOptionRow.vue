<script setup lang="ts">
defineProps<{
  option: AnswerOptionEditorResponseDto
  label: string
  isTrueFalse: boolean
  isTrueFalseReady: boolean
  isBusy: boolean
  isDeleting: boolean
}>()

const emit = defineEmits<{
  toggleCorrect: [option: AnswerOptionEditorResponseDto]
  clearImage: [option: AnswerOptionEditorResponseDto]
  delete: [optionId: number]
}>()

const { t } = useI18n()
</script>

<template>
  <div
    class="px-3 py-2 rounded-xl border flex items-center justify-between gap-2 text-xs"
    :class="
      option.isCorrect
        ? 'border-emerald-500/40 bg-emerald-500/10'
        : 'border-surface-200 dark:border-surface-800'
    "
  >
    <div class="flex items-center gap-2 min-w-0 flex-1">
      <button
        type="button"
        class="px-2 py-0.5 rounded-md font-semibold transition-colors cursor-pointer shrink-0"
        :class="
          option.isCorrect
            ? 'bg-emerald-600 text-white'
            : 'bg-surface-200 dark:bg-surface-700 text-surface-700 dark:text-surface-200'
        "
        :disabled="isBusy || (isTrueFalse && !isTrueFalseReady)"
        @click="emit('toggleCorrect', option)"
      >
        {{
          option.isCorrect
            ? '✓ ' + t('instructor.optionIsCorrect')
            : t('instructor.optionIsCorrect')
        }}
      </button>

      <div class="min-w-0 space-y-1">
        <span class="block truncate font-medium">
          {{ label }}
        </span>
        <AuthFileImage
          v-if="option.imageId && !isTrueFalse"
          :file-id="option.imageId"
          :alt="t('quizzes.optionImageAlt')"
          class="max-h-20"
        />
      </div>
    </div>

    <div class="flex items-center gap-1 shrink-0">
      <Button
        v-if="option.imageId && !isTrueFalse"
        :label="t('instructor.clearQuestionImage')"
        severity="secondary"
        text
        size="small"
        :disabled="isBusy"
        @click="emit('clearImage', option)"
      />

      <!-- U správně nastaveného True/False se odpovědi nemažou -->
      <Button
        v-if="!isTrueFalse || !isTrueFalseReady"
        icon="oi oi-trash"
        severity="danger"
        text
        rounded
        size="small"
        :aria-label="t('common.delete')"
        :loading="isDeleting"
        :disabled="isBusy"
        @click="emit('delete', option.id)"
      />
    </div>
  </div>
</template>
