<script setup lang="ts">
const { t } = useI18n()
const route = useRoute()
const router = useRouter()
const toast = useToast()

const courseId = computed(() => parsePositiveId(route.params.courseId))
const lessonId = computed(() => parsePositiveId(route.params.lessonId))

const {
  data: lesson,
  isLoading,
  isFetching,
  isError,
  error,
  refetch: refetchLesson,
} = useLessonDetailQuery(lessonId)

const updateProgressMutation = useUpdateLessonProgressMutation()

const videoObjectUrl = ref<string | null>(null)
const videoLoading = ref(false)
const videoError = ref<string | null>(null)

const isCompleted = computed(() => lesson.value?.isCompleted === true)
const prevLesson = computed(() => lesson.value?.previousLesson ?? null)
const nextLesson = computed(() => lesson.value?.nextLesson ?? null)
const attachments = computed(() => lesson.value?.attachments ?? [])

watch(
  () => lesson.value?.videoId ?? null,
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

async function handleToggleComplete() {
  if (!lesson.value || updateProgressMutation.isPending.value) {
    return
  }

  try {
    await updateProgressMutation.mutateAsync({
      lessonId: lesson.value.id,
      payload: { isCompleted: !isCompleted.value },
    })

    toast.add({
      severity: 'success',
      summary: t('lessons.progressUpdated'),
      life: 2500,
    })
  } catch (err) {
    toast.add({
      severity: 'error',
      summary: getApiErrorMessage(err),
      life: 4000,
    })
  }
}
</script>

<template>
  <div class="space-y-6">
    <div class="flex items-center justify-between gap-3">
      <Button
        :label="t('lessons.backToCourse')"
        icon="oi oi-arrow-left"
        severity="secondary"
        text
        size="small"
        @click="router.push({ name: 'course-detail', params: { id: courseId } })"
      />

      <RefreshButton
        v-if="lessonId > 0"
        :loading="isFetching"
        @refresh="refetchLesson()"
      />
    </div>

    <div v-if="isLoading" class="space-y-4">
      <Skeleton height="6rem" class="rounded-2xl" />
      <Skeleton height="18rem" class="rounded-2xl" />
    </div>

    <Message v-else-if="isError" severity="error" :closable="false">
      {{ getApiErrorMessage(error) }}
    </Message>

    <template v-else-if="lesson">
      <!-- Hlavička lekce + označení dokončení -->
      <div
        class="p-6 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 flex flex-col sm:flex-row sm:items-center justify-between gap-4 shadow-xs"
      >
        <div class="space-y-1">
          <div class="flex items-center gap-2">
            <span class="text-xs font-bold text-primary uppercase">
              {{ t('lessons.lesson') }} #{{ lesson.order }}
            </span>

            <Tag
              :value="isCompleted ? t('lessons.completed') : t('lessons.incomplete')"
              :severity="isCompleted ? 'success' : 'secondary'"
            />
          </div>

          <h1
            data-testid="lesson-title"
            class="text-2xl font-bold text-surface-900 dark:text-surface-0"
          >
            {{ lesson.title }}
          </h1>

          <p v-if="lesson.sectionTitle" class="text-xs text-surface-500">
            {{ lesson.sectionTitle }}
          </p>
        </div>

        <Button
          :label="isCompleted ? t('lessons.markIncomplete') : t('lessons.markComplete')"
          :icon="isCompleted ? 'oi oi-check-circle' : 'oi oi-circle-off'"
          :severity="isCompleted ? 'success' : 'primary'"
          :outlined="isCompleted"
          size="small"
          :loading="updateProgressMutation.isPending.value"
          :disabled="updateProgressMutation.isPending.value"
          @click="handleToggleComplete"
        />
      </div>

      <!-- Výukové video -->
      <div
        v-if="lesson.videoId"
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
          <video :src="videoObjectUrl" controls class="w-full h-full" :title="lesson.title" />
        </div>
      </div>

      <!-- Formátovaný obsah lekce -->
      <article
        class="lesson-content ql-editor p-6 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 text-surface-800 dark:text-surface-100"
        v-html="sanitizeHtml(lesson.content)"
      />

      <!-- Studijní materiály a přílohy ke stažení -->
      <LessonAttachmentsCard :attachments="attachments" />

      <!-- Navigace mezi lekcemi -->
      <div class="flex items-center justify-between gap-3 pt-2">
        <Button
          v-if="prevLesson"
          :label="`${t('lessons.prevLesson')}: ${prevLesson.title}`"
          icon="oi oi-chevron-left"
          severity="secondary"
          outlined
          size="small"
          @click="
            router.push({
              name: 'lesson-detail',
              params: { courseId, lessonId: prevLesson.id },
            })
          "
        />

        <div v-else />

        <Button
          v-if="nextLesson"
          :label="`${t('lessons.nextLesson')}: ${nextLesson.title}`"
          icon="oi oi-chevron-right"
          icon-pos="right"
          size="small"
          @click="
            router.push({
              name: 'lesson-detail',
              params: { courseId, lessonId: nextLesson.id },
            })
          "
        />
      </div>
    </template>
  </div>
</template>

<style scoped>
.lesson-content {
  height: auto;
  overflow: visible;
  line-height: 1.7;
}

.lesson-content :deep(h1) {
  font-size: 1.875rem;
  font-weight: 700;
  margin-bottom: 1rem;
}

.lesson-content :deep(h2) {
  font-size: 1.5rem;
  font-weight: 600;
  margin-bottom: 0.75rem;
}

.lesson-content :deep(p) {
  margin-bottom: 0.75rem;
}

.lesson-content :deep(ol),
.lesson-content :deep(ul) {
  margin-bottom: 1rem;
}

.lesson-content :deep(a) {
  color: var(--p-primary-color);
  text-decoration: underline;
}
</style>
