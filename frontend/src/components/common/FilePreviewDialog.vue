<script setup lang="ts">
const visible = defineModel<boolean>('visible', { default: false })

const props = defineProps<{
  attachment: AttachmentResponseDto | null
}>()

const { t } = useI18n()

const previewUrl = ref<string | null>(null)
const isLoading = ref(false)
const errorMessage = ref<string | null>(null)
let requestId = 0

const previewType = computed(() => {
  const mime = props.attachment?.contentType?.toLowerCase() ?? ''

  if (/^image\/(jpeg|png|gif|webp)$/.test(mime)) return 'image'
  if (mime === 'application/pdf') return 'pdf'
  if (/^video\/(mp4|webm|ogg)$/.test(mime)) return 'video'

  return null
})

function clearPreview() {
  requestId++

  if (previewUrl.value) {
    URL.revokeObjectURL(previewUrl.value)
    previewUrl.value = null
  }

  isLoading.value = false
  errorMessage.value = null
}

watch([visible, () => props.attachment?.id], async ([isOpen, fileId]) => {
  clearPreview()

  if (!isOpen || !fileId) return

  const currentRequest = requestId
  isLoading.value = true

  try {
    const { blob } = await filesService.download(fileId)

    if (currentRequest !== requestId) return

    previewUrl.value = URL.createObjectURL(blob)
  } catch (err) {
    if (currentRequest !== requestId) return

    errorMessage.value = getApiErrorMessage(err)
  } finally {
    if (currentRequest === requestId) {
      isLoading.value = false
    }
  }
})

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

    <Message v-else-if="errorMessage" severity="error">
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
        :disabled="!attachment"
        @click="attachment && downloadAndSaveFile(attachment.id, attachment.fileName)"
      />
    </div>
  </Dialog>
</template>
