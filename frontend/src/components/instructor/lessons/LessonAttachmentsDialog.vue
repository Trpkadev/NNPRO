<script setup lang="ts">
import FileUpload, { type FileUploadSelectEvent } from 'openvue/fileupload'
const visible = defineModel<boolean>('visible', { default: false })

const props = defineProps<{
  lesson: Pick<LessonResponseDto, 'id' | 'title'> | LessonSummaryResponseDto | null
}>()

const { t } = useI18n()

const lessonId = computed(() => props.lesson?.id ?? 0)
const isEnabled = computed(() => visible.value && lessonId.value > 0)

const { data: lessonDetail, isLoading, refetch } = useLessonDetailQuery(lessonId, isEnabled)

const addMutation = useAddLessonAttachmentMutation()
const deleteMutation = useDeleteLessonAttachmentMutation()

const attachments = computed(() => lessonDetail.value?.attachments ?? [])
const selectedFile = ref<File | null>(null)

const fileUpload = useTemplateRef<{ clear: () => void }>('fileUpload')
const isUploading = ref(false)
const deletingAttachmentId = ref<number | null>(null)
const downloadingId = ref<number | null>(null)
const previewVisible = ref(false)
const previewAttachment = ref<AttachmentResponseDto | null>(null)
const errorMessage = ref<string | null>(null)

watch(visible, (isOpen) => {
  if (isOpen) {
    selectedFile.value = null
    fileUpload.value?.clear()
    errorMessage.value = null
  }
})

function handleFileSelected(event: FileUploadSelectEvent) {
  selectedFile.value = event.files[0] ?? null
}

async function handleAdd() {
  if (!props.lesson || !selectedFile.value) {
    errorMessage.value = t('validation.required')
    return
  }

  errorMessage.value = null
  isUploading.value = true

  try {
    const fileId = await filesService.upload(selectedFile.value)
    await addMutation.mutateAsync({
      lessonId: props.lesson.id,
      fileId,
    })
    selectedFile.value = null
    fileUpload.value?.clear()
    await refetch()
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err)
  } finally {
    isUploading.value = false
  }
}

async function handleRemove(attachmentId: number) {
  if (!props.lesson) return
  errorMessage.value = null
  deletingAttachmentId.value = attachmentId
  try {
    await deleteMutation.mutateAsync({
      lessonId: props.lesson.id,
      attachmentId,
    })
    await refetch()
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err)
  } finally {
    deletingAttachmentId.value = null
  }
}

async function handleDownload(attachment: AttachmentResponseDto) {
  downloadingId.value = attachment.id
  try {
    await downloadAndSaveFile(attachment.id, attachment.fileName)
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err)
  } finally {
    downloadingId.value = null
  }
}
function handlePreview(attachment: AttachmentResponseDto) {
  previewAttachment.value = attachment
  previewVisible.value = true
}

function canPreview(attachment: AttachmentResponseDto): boolean {
  const mime = attachment.contentType?.toLowerCase() ?? ''

  return (
    /^image\/(jpeg|png|gif|webp)$/.test(mime) ||
    mime === 'application/pdf' ||
    /^video\/(mp4|webm|ogg)$/.test(mime)
  )
}
</script>

<template>
  <Dialog
    v-model:visible="visible"
    modal
    :header="t('instructor.attachmentsDialogTitle', { title: lesson?.title ?? '' })"
    :style="{ width: '36rem', maxWidth: '95vw' }"
  >
    <div class="space-y-5">
      <Message v-if="errorMessage" severity="error" :closable="false">
        {{ errorMessage }}
      </Message>

      <!-- Seznam existujících příloh -->
      <div class="space-y-2">
        <div v-if="isLoading" class="space-y-2">
          <Skeleton v-for="n in 2" :key="n" height="2.75rem" class="rounded-xl" />
        </div>

        <p
          v-else-if="attachments.length === 0"
          class="text-xs text-surface-500 italic py-2 text-center"
        >
          {{ t('lessons.noAttachments') }}
        </p>

        <div v-else class="space-y-2">
          <div
            v-for="item in attachments"
            :key="item.id"
            class="p-3 rounded-xl border border-surface-200 dark:border-surface-800 flex items-center justify-between gap-3"
          >
            <div class="min-w-0">
              <p class="text-sm font-semibold truncate">{{ item.fileName }}</p>
              <p class="text-xs text-surface-500 truncate">
                {{ item.contentType || 'file' }}
                <span v-if="item.sizeBytes">&bull; {{ formatBytes(item.sizeBytes) }}</span>
              </p>
            </div>

            <div class="flex items-center gap-1">
              <Button
                v-if="canPreview(item)"
                icon="oi oi-eye"
                severity="secondary"
                text
                rounded
                size="small"
                :aria-label="t('lessons.previewAttachment')"
                @click="handlePreview(item)"
              />
              <Button
                icon="oi oi-download"
                severity="secondary"
                text
                rounded
                size="small"
                :aria-label="t('lessons.downloadAttachment')"
                :loading="downloadingId === item.id"
                @click="handleDownload(item)"
              />
              <Button
                icon="oi oi-trash"
                severity="danger"
                text
                rounded
                size="small"
                :aria-label="t('common.delete')"
                :loading="deleteMutation.isPending.value && deletingAttachmentId === item.id"
                @click="handleRemove(item.id)"
              />
            </div>
          </div>
        </div>
      </div>

      <!-- Formulář pro nahrání nové přílohy -->
      <form
        class="p-4 rounded-xl bg-surface-50 dark:bg-surface-800/50 border border-surface-200 dark:border-surface-800 space-y-3"
        @submit.prevent="handleAdd"
      >
        <div class="space-y-1">
          <span class="block text-xs font-medium">
            {{ t('instructor.attachmentFile') }}
          </span>
          <FileUpload
            ref="fileUpload"
            mode="basic"
            name="file"
            customUpload
            :auto="false"
            :choose-label="t('instructor.attachmentFile')"
            :disabled="isUploading || addMutation.isPending.value"
            @select="handleFileSelected"
          />
          <p v-if="selectedFile" class="text-xs text-surface-500">
            {{ selectedFile.name }}
          </p>
        </div>

        <div class="flex justify-end">
          <Button
            type="submit"
            :label="t('instructor.addAttachmentBtn')"
            icon="oi oi-plus"
            size="small"
            :loading="isUploading || addMutation.isPending.value"
            :disabled="!selectedFile || isUploading || addMutation.isPending.value"
          />
        </div>
      </form>
    </div>
  </Dialog>
  <FilePreviewDialog v-model:visible="previewVisible" :attachment="previewAttachment" />
</template>
