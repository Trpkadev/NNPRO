<script setup lang="ts">
const props = defineProps<{
  videoId: number
  title: string
}>()

const { t } = useI18n()

const videoObjectUrl = ref<string | null>(null)
const videoLoading = ref(false)
const videoError = ref<string | null>(null)

watch(
  () => props.videoId,
  async (videoId) => {
    if (videoObjectUrl.value) {
      URL.revokeObjectURL(videoObjectUrl.value)
      videoObjectUrl.value = null
    }

    videoError.value = null

    if (!videoId) {
      videoLoading.value = false
      return
    }

    videoLoading.value = true
    try {
      const { blob } = await filesService.download(videoId)
      videoObjectUrl.value = URL.createObjectURL(blob)
    } catch (err) {
      videoError.value = getApiErrorMessage(err, t('courses.loadError'))
    } finally {
      videoLoading.value = false
    }
  },
  { immediate: true },
)

onBeforeUnmount(() => {
  if (videoObjectUrl.value) {
    URL.revokeObjectURL(videoObjectUrl.value)
  }
})
</script>

<template>
  <div
    class="p-5 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 space-y-3"
  >
    <div class="flex items-center justify-between gap-2">
      <h2 class="text-base font-bold flex items-center gap-2">
        <i class="oi oi-video text-primary" />
        <span>{{ t('lessons.videoSection') }}</span>
      </h2>
    </div>

    <div v-if="videoLoading">
      <Skeleton height="16rem" class="rounded-xl" />
    </div>

    <Message v-else-if="videoError" severity="error" :closable="false">
      {{ videoError }}
    </Message>

    <div
      v-else-if="videoObjectUrl"
      class="aspect-video w-full rounded-xl overflow-hidden bg-black border border-surface-200 dark:border-surface-800"
    >
      <video :src="videoObjectUrl" controls class="w-full h-full" :title="title" />
    </div>
  </div>
</template>
