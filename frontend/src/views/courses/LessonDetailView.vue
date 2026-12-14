<script setup lang="ts">
const { t } = useI18n()
const route = useRoute()
const router = useRouter()
const toast = useToast()
const authStore = useAuthStore()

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

const isCompleted = computed(() => lesson.value?.isCompleted === true)
const prevLesson = computed(() => lesson.value?.previousLesson ?? null)
const nextLesson = computed(() => lesson.value?.nextLesson ?? null)
const attachments = computed(() => lesson.value?.attachments ?? [])

const youtubeEmbedUrl = computed(() => {
  const html = sanitizeHtml(lesson.value?.content)
  const doc = new DOMParser().parseFromString(html, 'text/html')

  for (const link of doc.querySelectorAll('a[href]')) {
    const href = link.getAttribute('href')
    if (!href) continue

    try {
      const url = new URL(href)

      if (url.protocol !== 'https:') continue

      if (!['youtube.com', 'www.youtube.com', 'm.youtube.com', 'youtu.be'].includes(url.hostname)) {
        continue
      }

      const embedUrl = getYoutubeEmbedUrl(url.href)
      if (embedUrl) return embedUrl
    } catch {
      continue
    }
  }

  return null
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

      <RefreshButton v-if="lessonId > 0" :loading="isFetching" @refresh="refetchLesson()" />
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
              v-if="authStore.isStudent"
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
          v-if="authStore.isStudent"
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
      <LessonVideoCard v-if="lesson.videoId" :video-id="lesson.videoId" :title="lesson.title" />
      <div
        v-if="youtubeEmbedUrl"
        class="p-5 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800"
      >
        <div class="aspect-video w-full overflow-hidden rounded-xl">
          <iframe
            :src="youtubeEmbedUrl"
            :title="lesson.title"
            class="w-full h-full"
            allow="
              accelerometer;
              autoplay;
              clipboard-write;
              encrypted-media;
              gyroscope;
              picture-in-picture;
              web-share;
            "
            referrerpolicy="strict-origin-when-cross-origin"
            allowfullscreen
          />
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
