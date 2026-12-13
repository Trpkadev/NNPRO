<script setup lang="ts">
import FileUpload, { type FileUploadSelectEvent } from 'openvue/fileupload'
const props = defineProps<{
  questionId: number
  isMultipleChoice: boolean
  disabled: boolean
}>()

const emit = defineEmits<{
  error: [message: string | null]
  'update:busy': [busy: boolean]
}>()

const { t } = useI18n()
const createOptionMutation = useCreateAnswerOptionMutation()

const newText = ref('')
const newIsCorrect = ref(false)
const newImageFile = ref<File | null>(null)
const imageUpload = useTemplateRef<{ clear: () => void }>('imageUpload')
const isSaving = ref(false)

const isSubmitting = computed(() => isSaving.value || createOptionMutation.isPending.value)

watch(isSubmitting, (busy) => {
  emit('update:busy', busy)
})

function handleNewImageSelected(event: FileUploadSelectEvent) {
  newImageFile.value = event.files[0] ?? null
}

async function handleAddOption() {
  if (props.disabled || isSubmitting.value) return

  emit('error', null)

  if (!newText.value.trim()) {
    emit('error', t('validation.required'))
    return
  }

  isSaving.value = true

  try {
    let imageId: number | null = null
    if (newImageFile.value) {
      imageId = await filesService.upload(newImageFile.value)
    }

    await createOptionMutation.mutateAsync({
      questionId: props.questionId,
      payload: {
        text: newText.value.trim(),
        imageId,
        // U SingleChoice vybereme správnou odpověď až po přidání
        isCorrect: props.isMultipleChoice && newIsCorrect.value,
      },
    })

    newText.value = ''
    newIsCorrect.value = false
    newImageFile.value = null
    imageUpload.value?.clear()
  } catch (err) {
    emit('error', getApiErrorMessage(err, t('instructor.quizLockedByAttemptsError')))
  } finally {
    isSaving.value = false
  }
}
</script>

<template>
  <form class="flex flex-col gap-2 pt-1" @submit.prevent="handleAddOption">
    <div class="flex flex-wrap items-center gap-2">
      <InputText
        v-model="newText"
        :placeholder="t('instructor.optionTextPlaceholder')"
        :aria-label="t('instructor.optionTextPlaceholder')"
        size="small"
        class="flex-1 min-w-40"
        :disabled="disabled || isSubmitting"
      />

      <label
        v-if="isMultipleChoice"
        class="flex items-center gap-1.5 text-xs cursor-pointer select-none px-2"
      >
        <Checkbox v-model="newIsCorrect" binary :disabled="disabled || isSubmitting" />
        <span>{{ t('instructor.optionIsCorrect') }}</span>
      </label>

      <Button
        type="submit"
        :label="t('instructor.addOption')"
        icon="oi oi-plus"
        size="small"
        severity="secondary"
        outlined
        :loading="isSubmitting"
        :disabled="disabled || isSubmitting || !newText.trim()"
      />
    </div>

    <div class="space-y-1">
      <label class="block text-xs text-surface-500">
        {{ t('instructor.optionImageLabel') }}
      </label>
      <FileUpload
        ref="imageUpload"
        mode="basic"
        name="image"
        accept="image/*"
        customUpload
        :auto="false"
        :choose-label="t('instructor.optionImageLabel')"
        :disabled="disabled || isSubmitting"
        @select="handleNewImageSelected"
      />
      <p v-if="newImageFile" class="text-xs text-surface-500">
        {{ newImageFile.name }}
      </p>
    </div>
  </form>
</template>
