<script setup lang="ts">
const props = defineProps<{
  file: File | null
}>()

const previewUrl = ref<string | null>(null)

watch(
  () => props.file,
  (file) => {
    if (previewUrl.value) {
      URL.revokeObjectURL(previewUrl.value)
      previewUrl.value = null
    }

    if (file) {
      previewUrl.value = URL.createObjectURL(file)
    }
  },
  { immediate: true },
)

onBeforeUnmount(() => {
  if (previewUrl.value) {
    URL.revokeObjectURL(previewUrl.value)
  }
})
</script>

<template>
  <div v-if="previewUrl && file" class="mt-2">
    <img
      v-if="file.type.startsWith('image/')"
      :src="previewUrl"
      :alt="file.name"
      class="max-h-40 max-w-full rounded-xl object-contain"
    />

    <video
      v-else-if="file.type.startsWith('video/')"
      :src="previewUrl"
      controls
      class="w-full max-w-md max-h-56 rounded-xl bg-black"
    />
  </div>
</template>
