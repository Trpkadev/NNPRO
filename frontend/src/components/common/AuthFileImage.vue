<script setup lang="ts">
const props = defineProps<{
  fileId: number
  alt?: string
}>()

const objectUrl = ref<string | null>(null)

async function loadImage(fileId: number) {
  if (objectUrl.value) {
    URL.revokeObjectURL(objectUrl.value)
    objectUrl.value = null
  }

  try {
    const { blob } = await filesService.download(fileId)
    objectUrl.value = URL.createObjectURL(blob)
  } catch {
    objectUrl.value = null
  }
}

watch(
  () => props.fileId,
  (fileId) => {
    void loadImage(fileId)
  },
  { immediate: true },
)

onBeforeUnmount(() => {
  if (objectUrl.value) {
    URL.revokeObjectURL(objectUrl.value)
  }
})
</script>

<template>
  <img
    v-if="objectUrl"
    :src="objectUrl"
    :alt="alt ?? ''"
    class="max-h-56 max-w-full rounded-xl object-contain"
  />
</template>
