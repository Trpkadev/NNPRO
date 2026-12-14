<script setup lang="ts">
const visible = defineModel<boolean>('visible', { default: false })

const props = defineProps<{
  attachment: AttachmentResponseDto | null
}>()

const { t } = useI18n()
const toast = useToast()

const previewUrl = ref<string | null>(null)
const downloadedFileName = ref<string | null>(null)
const isLoading = ref(false)
const isDownloading = ref(false)
const errorMessage = ref<string | null>(null)
let requestId = 0

const previewType = computed(() => getFilePreviewType(props.attachment?.contentType))

function clearPreview() {
  requestId++

  if (previewUrl.value) {
    URL.revokeObjectURL(previewUrl.value)
    previewUrl.value = null
  }

  downloadedFileName.value = null
  isLoading.value = false
  errorMessage.value = null
}

watch([visible, () => props.attachment?.id, previewType], async ([isOpen, fileId, type]) => {
  clearPreview()

  if (!isOpen || !fileId || !type) return

  const currentRequest = requestId
  isLoading.value = true

  try {
    const { blob, fileName } = await filesService.download(fileId)

    if (currentRequest !== requestId) return

    previewUrl.value = URL.createObjectURL(blob)
    downloadedFileName.value = fileName
  } catch (err) {
    if (currentRequest !== requestId) return

    errorMessage.value = getApiErrorMessage(err)
  } finally {
    if (currentRequest === requestId) {
      isLoading.value = false
    }
  }
})

async function handleDownload() {
  if (!props.attachment || isDownloading.value) return

  if (previewUrl.value) {
    triggerFileDownload(
      previewUrl.value,
      downloadedFileName.value || props.attachment.fileName || 'download',
    )
    return
  }

  isDownloading.value = true
  try {
    await downloadAndSaveFile(props.attachment.id, props.attachment.fileName)
  } catch (err) {
    toast.add({
      severity: 'error',
      summary: getApiErrorMessage(err),
      life: 4000,
    })
  } finally {
    isDownloading.value = false
  }
}

onBeforeUnmount(clearPreview)
</script>

<template>
  <Dialog
    v-model:visible="visible"
    modal
    :header="attachment?.fileName ?? ''"
    :style="{ width: '56rem', maxWidth: '95vw' }"
  >
    <Skeleton v-if="isLoading" height="18rem" />

    <Message v-else-if="errorMessage" severity="error" :closable="false">
      {{ errorMessage }}
    </Message>

    <div v-else-if="previewUrl" class="flex justify-center">
      <img
        v-if="previewType === 'image'"
        :src="previewUrl"
        :alt="attachment?.fileName ?? ''"
        class="max-w-full max-h-[70vh] object-contain rounded-xl"
      />

      <iframe
        v-else-if="previewType === 'pdf'"
        :src="previewUrl"
        title="PDF preview"
        class="w-full h-[70vh] rounded-xl"
      />

      <video
        v-else-if="previewType === 'video'"
        :src="previewUrl"
        controls
        class="w-full max-h-[70vh] rounded-xl bg-black"
      />
    </div>

    <div class="flex justify-end mt-4">
      <Button
        :label="t('lessons.downloadAttachment')"
        icon="oi oi-download"
        severity="secondary"
        :loading="isDownloading"
        :disabled="!attachment || isDownloading"
        @click="handleDownload"
      />
    </div>
  </Dialog>
</template>
