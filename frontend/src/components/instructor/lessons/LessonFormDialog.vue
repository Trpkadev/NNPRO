<script setup lang="ts">
import FileUpload, { type FileUploadSelectEvent } from 'openvue/fileupload'
const visible = defineModel<boolean>('visible', { default: false })

const props = defineProps<{
  sectionId: number
  lesson?: LessonResponseDto | null
  defaultOrder?: number
}>()

const { t } = useI18n()

const createLessonMutation = useCreateLessonMutation()
const updateLessonMutation = useUpdateLessonMutation()

const lessonTitle = ref('')
const lessonOrder = ref<number | null>(1)
const lessonContent = ref('')
const lessonError = ref<string | null>(null)
const currentVideoId = ref<number | null>(null)
const selectedVideoFile = ref<File | null>(null)
const videoUpload = useTemplateRef<{ clear: () => void }>('videoUpload')
const clearExistingVideo = ref(false)
const isUploadingVideo = ref(false)

const isSaving = computed(
  () =>
    createLessonMutation.isPending.value ||
    updateLessonMutation.isPending.value ||
    isUploadingVideo.value,
)

watch(visible, (isOpen) => {
  if (isOpen) {
    lessonTitle.value = props.lesson?.title ?? ''
    lessonOrder.value = props.lesson?.order ?? props.defaultOrder ?? 1
    lessonContent.value = props.lesson?.content ?? ''
    currentVideoId.value = props.lesson?.videoId ?? null
    selectedVideoFile.value = null
    videoUpload.value?.clear()
    clearExistingVideo.value = false
    lessonError.value = null
  }
})

// Quill může vracet HTML i pro prázdný editor (nebo jen vložené ql-video iframe).
function isContentEmpty(content: string): boolean {
  if (/<iframe\b[^>]*\bsrc=/i.test(content)) {
    return false
  }

  const text = content
    .replace(/<[^>]*>/g, '')
    .replace(/&nbsp;|&#160;/gi, ' ')
    .trim()

  return text.length === 0
}

function handleVideoSelected(event: FileUploadSelectEvent) {
  selectedVideoFile.value = event.files[0] ?? null
  clearExistingVideo.value = false
}

function handleClearVideo() {
  selectedVideoFile.value = null
  videoUpload.value?.clear()
  clearExistingVideo.value = true
}
async function resolveVideoId(): Promise<number | null> {
  if (selectedVideoFile.value) {
    isUploadingVideo.value = true
    try {
      return await filesService.upload(selectedVideoFile.value)
    } finally {
      isUploadingVideo.value = false
    }
  }

  if (clearExistingVideo.value) {
    return null
  }

  return currentVideoId.value
}

async function handleSaveLesson() {
  lessonError.value = null

  if (!lessonTitle.value.trim() || isContentEmpty(lessonContent.value)) {
    lessonError.value = t('validation.required')
    return
  }

  if (
    lessonOrder.value === null ||
    !Number.isInteger(lessonOrder.value) ||
    lessonOrder.value < 1 ||
    lessonOrder.value > 65535
  ) {
    lessonError.value = t('validation.invalidNumberRange', { min: 1, max: 65535 })
    return
  }

  try {
    const videoId = await resolveVideoId()

    const payload = {
      title: lessonTitle.value.trim(),
      content: lessonContent.value,
      videoId,
      order: lessonOrder.value,
      sectionId: props.sectionId,
    }

    if (props.lesson) {
      await updateLessonMutation.mutateAsync({
        lessonId: props.lesson.id,
        payload,
      })
    } else {
      await createLessonMutation.mutateAsync(payload)
    }

    visible.value = false
  } catch (err) {
    lessonError.value = getApiErrorMessage(err)
  }
}
</script>

<template>
  <Dialog
    v-model:visible="visible"
    modal
    :header="lesson ? t('instructor.editLesson') : t('instructor.addLesson')"
    :style="{ width: '56rem', maxWidth: '95vw' }"
  >
    <form class="space-y-4" @submit.prevent="handleSaveLesson">
      <Message v-if="lessonError" severity="error" :closable="false">
        {{ lessonError }}
      </Message>

      <div class="grid grid-cols-1 sm:grid-cols-4 gap-3">
        <div class="sm:col-span-3 space-y-1">
          <label for="lesson-title-input" class="block text-sm font-medium">
            {{ t('instructor.lessonTitleLabel') }}
          </label>

          <InputText id="lesson-title-input" v-model="lessonTitle" class="w-full" required />
        </div>

        <div class="space-y-1">
          <label for="lesson-order-input" class="block text-sm font-medium">
            {{ t('instructor.lessonOrderLabel') }}
          </label>

          <InputNumber
            input-id="lesson-order-input"
            v-model="lessonOrder"
            :min="1"
            class="w-full"
          />
        </div>
      </div>

      <div class="space-y-2">
        <span class="block text-sm font-medium">
          {{ t('instructor.lessonVideoLabel') }}
        </span>

        <FileUpload
          ref="videoUpload"
          mode="basic"
          name="video"
          accept="video/*"
          :multiple="false"
          customUpload
          :auto="false"
          :choose-label="t('instructor.lessonVideoLabel')"
          :disabled="isSaving"
          @select="handleVideoSelected"
        />

        <LocalMediaPreview v-if="selectedVideoFile" :file="selectedVideoFile" />
        <p v-else-if="currentVideoId && !clearExistingVideo" class="text-xs text-surface-500">
          {{ t('instructor.lessonVideoAttached', { id: currentVideoId }) }}
        </p>

        <Button
          v-if="(currentVideoId && !clearExistingVideo) || selectedVideoFile"
          type="button"
          :label="t('instructor.clearLessonVideo')"
          severity="secondary"
          text
          size="small"
          @click="handleClearVideo"
        />
      </div>

      <!-- HTML editor obsahu lekce -->
      <LessonContentEditor v-model="lessonContent" />

      <div class="flex justify-end gap-2">
        <Button
          type="button"
          :label="t('common.cancel')"
          severity="secondary"
          text
          @click="visible = false"
        />

        <Button
          type="submit"
          :label="t('common.save')"
          icon="oi oi-check"
          :loading="isSaving"
          :disabled="isSaving"
        />
      </div>
    </form>
  </Dialog>
</template>
