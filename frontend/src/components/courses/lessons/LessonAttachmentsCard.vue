<script setup lang="ts">
defineProps<{
  attachments: AttachmentResponseDto[]
}>()

const { t } = useI18n()
const toast = useToast()

const downloadingId = ref<number | null>(null)
const previewVisible = ref(false)
const previewAttachment = ref<AttachmentResponseDto | null>(null)

async function handleDownload(attachment: AttachmentResponseDto) {
  if (downloadingId.value != null) return

  downloadingId.value = attachment.id

  try {
    await downloadAndSaveFile(attachment.id, attachment.fileName)
  } catch (err) {
    toast.add({
      severity: 'error',
      summary: getApiErrorMessage(err),
      life: 4000,
    })
  } finally {
    downloadingId.value = null
  }
}

function canPreview(attachment: AttachmentResponseDto): boolean {
  const mime = attachment.contentType?.toLowerCase() ?? ''

  return (
    /^image\/(jpeg|png|gif|webp)$/.test(mime) ||
    mime === 'application/pdf' ||
    /^video\/(mp4|webm|ogg)$/.test(mime)
  )
}

async function handleAttachmentClick(attachment: AttachmentResponseDto) {
  if (!canPreview(attachment)) {
    await handleDownload(attachment)
    return
  }

  previewAttachment.value = attachment
  previewVisible.value = true
}
</script>
