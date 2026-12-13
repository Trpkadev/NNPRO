<script setup lang="ts">
import axios from 'axios'
const visible = defineModel<boolean>('visible', { default: false })

const props = defineProps<{
  courseId: number | null
  courseTitle?: string
  needsAccessKey: boolean | null
}>()

const emit = defineEmits<{
  enrolled: [courseId: number]
}>()

const { t } = useI18n()
const toast = useToast()
const enrollMutation = useEnrollCourseMutation()

const accessKey = ref('')
const errorMessage = ref<string | null>(null)

watch(visible, (isOpen) => {
  if (isOpen) {
    accessKey.value = ''
    errorMessage.value = null
  }
})

async function handleEnroll() {
  if (!props.courseId || enrollMutation.isPending.value) return

  errorMessage.value = null

  const key = accessKey.value.trim()

  if (props.needsAccessKey === true && !key) {
    errorMessage.value = t('courses.accessKeyRequired')
    return
  }

  try {
    await enrollMutation.mutateAsync({
      courseId: props.courseId,
      accessKey: props.needsAccessKey === false ? null : key || null,
    })

    toast.add({
      severity: 'success',
      summary: t('courses.enrollSuccess'),
      life: 3000,
    })

    emit('enrolled', props.courseId)
    visible.value = false
  } catch (err) {
  errorMessage.value = getApiErrorMessage(err)

  if (axios.isAxiosError(err) && err.response?.status === 429) {
    const retryAfter = err.response.headers['retry-after']

    if (typeof retryAfter === 'string' && /^\d+$/.test(retryAfter)) {
      errorMessage.value += ` (${retryAfter} s)`
    }
  }
}
</script>

<template>
  <Dialog
    v-model:visible="visible"
    modal
    :closable="true"
    :show-header="true"
    :style="{ width: '34rem', maxWidth: '95vw' }"
  >
    <template #header>
      <h2 class="min-w-0 text-lg font-semibold leading-snug">
        {{ t('courses.enrollDialogTitle') }}
        <span v-if="courseTitle">: {{ courseTitle }}</span>
      </h2>
    </template>

    <template #closebutton="{ closeCallback }">
      <button
        type="button"
        class="shrink-0 flex items-center justify-center w-9 h-9 rounded-lg hover:bg-surface-100 dark:hover:bg-surface-800"
        :aria-label="t('common.close')"
        @click="closeCallback"
      >
        <span class="text-2xl leading-none" aria-hidden="true">×</span>
      </button>
    </template>

    <form class="space-y-4" @submit.prevent="handleEnroll">
      <p class="text-sm text-surface-600 dark:text-surface-400">
        {{
          needsAccessKey === true
            ? t('courses.enrollDialogDescLocked')
            : needsAccessKey === false
              ? t('courses.enrollDialogDescPublic')
              : t('courses.enrollDialogDesc')
        }}
      </p>

      <Message v-if="errorMessage" severity="error" :closable="false">
        {{ errorMessage }}
      </Message>

      <div v-if="needsAccessKey !== false" class="space-y-1.5">
        <label for="enroll-access-key" class="block text-sm font-medium">
          {{ t('courses.accessKeyLabel') }}
        </label>

        <Password
          input-id="enroll-access-key"
          v-model="accessKey"
          :placeholder="t('courses.accessKeyPlaceholder')"
          :feedback="false"
          toggle-mask
          fluid
        />
      </div>

      <div class="flex justify-end gap-2 pt-2">
        <Button
          type="button"
          :label="t('common.cancel')"
          severity="secondary"
          text
          @click="visible = false"
        />

        <Button
          type="submit"
          :label="t('courses.enrollBtn')"
          icon="oi oi-check"
          :loading="enrollMutation.isPending.value"
          :disabled="
            enrollMutation.isPending.value || (needsAccessKey === true && !accessKey.trim())
          "
        />
      </div>
    </form>
  </Dialog>
</template>
