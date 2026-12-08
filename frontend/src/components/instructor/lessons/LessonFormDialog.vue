<script setup lang="ts">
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
    clearExistingVideo.value = false
    lessonError.value = null
  }
})

// Quill může vracet HTML i pro prázdný editor.
function isContentEmpty(content: string): boolean {
  const text = content
    .replace(/<[^>]*>/g, '')
    .replace(/&nbsp;|&#160;/gi, ' ')
    .trim()

  return text.length === 0
}

function handleVideoSelected(event: Event) {
  const input = event.target as HTMLInputElement
  selectedVideoFile.value = input.files?.[0] ?? null
  clearExistingVideo.value = false
}

function handleClearVideo() {
  selectedVideoFile.value = null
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
        <label for="lesson-video-input" class="block text-sm font-medium">
          {{ t('instructor.lessonVideoLabel') }}
        </label>

        <input
          id="lesson-video-input"
          type="file"
          accept="video/*"
          class="block w-full text-sm text-surface-600 dark:text-surface-300"
          @change="handleVideoSelected"
        />

        <p v-if="selectedVideoFile" class="text-xs text-surface-500">
          {{ selectedVideoFile.name }}
        </p>
        <p
          v-else-if="currentVideoId && !clearExistingVideo"
          class="text-xs text-surface-500"
        >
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
      <div class="space-y-2">
        <div class="block text-sm font-medium">
          {{ t('instructor.lessonContentLabel') }}
        </div>

        <Editor v-model="lessonContent" editor-style="height: 260px" class="w-full">
          <template #toolbar>
            <span class="ql-formats">
              <select class="ql-header" aria-label="Heading">
                <option value="1"></option>
                <option value="2"></option>
                <option selected></option>
              </select>
            </span>

            <span class="ql-formats">
              <button type="button" class="ql-bold" aria-label="Bold"></button>
              <button type="button" class="ql-italic" aria-label="Italic"></button>
              <button type="button" class="ql-underline" aria-label="Underline"></button>
            </span>

            <span class="ql-formats">
              <button
                type="button"
                class="ql-list"
                value="ordered"
                aria-label="Ordered list"
              ></button>
              <button
                type="button"
                class="ql-list"
                value="bullet"
                aria-label="Bullet list"
              ></button>
            </span>

            <span class="ql-formats">
              <button type="button" class="ql-link" aria-label="Link"></button>
              <button type="button" class="ql-clean" aria-label="Remove formatting"></button>
            </span>
          </template>
        </Editor>
      </div>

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
