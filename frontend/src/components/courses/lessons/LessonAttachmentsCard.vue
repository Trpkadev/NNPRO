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

<template>
  <section
    class="p-5 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 space-y-3"
  >
    <h2 class="text-base font-bold flex items-center gap-2">
      <i class="oi oi-paperclip text-primary" />
      <span>{{ t('lessons.attachmentsSection') }}</span>
    </h2>

    <p v-if="attachments.length === 0" class="text-xs text-surface-500 italic">
      {{ t('lessons.noAttachments') }}
    </p>

    <div v-else class="grid grid-cols-1 sm:grid-cols-2 gap-3">
      <button
        v-for="att in attachments"
        :key="att.id"
        type="button"
        class="p-3.5 rounded-xl border border-surface-200 dark:border-surface-800 hover:border-primary/60 flex items-center justify-between gap-3 text-left transition-colors bg-transparent cursor-pointer"
        :disabled="downloadingId === att.id"
        @click="handleAttachmentClick(att)"
      >
        <div class="flex items-center gap-3 min-w-0">
          <div
            class="w-9 h-9 rounded-lg bg-primary/10 text-primary flex items-center justify-center shrink-0"
          >
            <i :class="canPreview(att) ? 'oi oi-eye' : 'oi oi-download'" />
          </div>

          <div class="min-w-0">
            <p class="text-sm font-semibold text-surface-900 dark:text-surface-0 truncate">
              {{ att.fileName }}
            </p>

            <p class="text-xs text-surface-500">
              {{ att.contentType || 'Document' }}
              <span v-if="att.sizeBytes">&bull; {{ formatBytes(att.sizeBytes) }}</span>
            </p>
          </div>
        </div>

        <span class="text-xs font-semibold text-primary shrink-0">
          {{
            downloadingId === att.id
              ? t('common.loading')
              : canPreview(att)
                ? t('lessons.previewAttachment')
                : t('lessons.downloadAttachment')
          }}
        </span>
      </button>
    </div>
  </section>

  <FilePreviewDialog v-model:visible="previewVisible" :attachment="previewAttachment" />
</template>
