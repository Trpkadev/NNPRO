<script setup lang="ts">
const { t } = useI18n()
const route = useRoute()
const router = useRouter()
const confirm = useConfirm()
const toast = useToast()
const authStore = useAuthStore()

const { canManageCourses } = usePermissions()

const courseId = computed(() => parsePositiveId(route.params.id))

const {
  data: course,
  isLoading: courseLoading,
  isFetching: courseFetching,
  isError: courseError,
  error: courseErrorObj,
  refetch: refetchCourse,
} = useCourseDetailQuery(courseId)

const unenrollMutation = useUnenrollCourseMutation()

const isForbiddenError = computed(() => isApiErrorStatus(courseErrorObj.value, 403))

// Přístup k obsahu určuje backend.
const canViewContent = computed(() => course.value?.hasAccess === true)

const instructors = computed(() => course.value?.instructors ?? [])

const sections = computed(() => {
  if (!canViewContent.value) return []
  return [...(course.value?.sections ?? [])].sort((a, b) => a.order - b.order)
})

// Student má přístup ke kurzu prostřednictvím zápisu.
// Pro lektory a adminy používáme hasAccess pouze pro přístup k obsahu.
const isEnrolled = computed(() => authStore.isStudent && canViewContent.value)

const completedCount = computed(() => course.value?.completedLessons ?? 0)
const totalCourseLessons = computed(() => course.value?.totalLessons ?? 0)
const progressPercent = computed(() => Math.round(Number(course.value?.progressPercent ?? 0)))

const enrollDialogVisible = ref(false)

function handleUnenroll() {
  if (!isEnrolled.value || unenrollMutation.isPending.value) return

  confirm.require({
    header: t('courses.unenrollBtn'),
    message: t('courses.unenrollConfirm'),
    acceptLabel: t('common.yes'),
    rejectLabel: t('common.no'),
    acceptProps: { severity: 'danger' },

    accept: async () => {
      try {
        await unenrollMutation.mutateAsync(courseId.value)

        toast.add({
          severity: 'info',
          summary: t('courses.unenrollSuccess'),
          life: 3000,
        })
      } catch (err) {
        toast.add({
          severity: 'error',
          summary: getApiErrorMessage(err),
          life: 4000,
        })
      }
    },
  })
}
</script>

<template>
  <div class="space-y-6">
    <div class="flex flex-wrap items-center justify-between gap-3">
      <Button
        :label="t('courses.backToCatalog')"
        icon="oi oi-arrow-left"
        severity="secondary"
        text
        size="small"
        @click="router.push({ name: 'home' })"
      />

      <div class="flex items-center gap-2">
        <RefreshButton v-if="courseId > 0" :loading="courseFetching" @refresh="refetchCourse()" />

        <Button
          v-if="canManageCourses && canViewContent && courseId > 0 && course"
          :label="t('courses.manageInStudio')"
          icon="oi oi-cog"
          severity="warn"
          outlined
          size="small"
          @click="router.push({ name: 'instructor-course-editor', params: { id: courseId } })"
        />
      </div>
    </div>

    <Message v-if="courseId === 0" severity="error" :closable="false">
      {{ t('courses.courseNotFound') }}
    </Message>

    <div v-else-if="courseLoading" class="space-y-4">
      <Skeleton height="10rem" class="rounded-2xl" />
      <Skeleton height="14rem" class="rounded-2xl" />
    </div>

    <div v-else-if="courseError" class="space-y-4">
      <div
        v-if="authStore.isStudent && isForbiddenError"
        class="p-6 rounded-2xl border border-surface-200 dark:border-surface-800 bg-surface-0 dark:bg-surface-900 text-center space-y-3"
      >
        <i class="oi oi-lock text-3xl text-surface-400" />

        <p data-testid="course-content-locked" class="font-semibold">
          {{ t('courses.contentLockedTitle') }}
        </p>

        <p class="text-sm text-surface-500">
          {{ t('courses.contentLockedDescription') }}
        </p>

        <div class="flex flex-wrap items-center justify-center gap-2 pt-1">
          <Button
            data-testid="course-enroll"
            :label="t('courses.enrollBtn')"
            icon="oi oi-user-plus"
            size="small"
            @click="enrollDialogVisible = true"
          />

          <Button
            :label="t('courses.backToCatalog')"
            icon="oi oi-arrow-left"
            severity="secondary"
            outlined
            size="small"
            @click="router.push({ name: 'home' })"
          />
        </div>
      </div>

      <Message v-else-if="isForbiddenError" severity="warn" :closable="false">
        {{ getApiErrorMessage(courseErrorObj, t('courses.loadError')) }}
      </Message>

      <Message v-else severity="error" :closable="false">
        {{ getApiErrorMessage(courseErrorObj, t('courses.loadError')) }}
      </Message>
    </div>

    <template v-else-if="course">
      <!-- Základní informace o kurzu -->
      <CourseOverviewCard
        :course="course"
        :instructors="instructors"
        :is-enrolled="isEnrolled"
        :is-student="authStore.isStudent"
        :unenroll-pending="unenrollMutation.isPending.value"
        :show-progress="canViewContent && totalCourseLessons > 0"
        :completed-count="completedCount"
        :total-course-lessons="totalCourseLessons"
        :progress-percent="progressPercent"
        @enroll="enrollDialogVisible = true"
        @unenroll="handleUnenroll"
      />

      <!-- Obsah kurzu -->
      <section data-testid="course-curriculum" class="space-y-4">
        <h2 class="text-lg font-bold">
          {{ t('courses.curriculum') }}
        </h2>

        <!-- Uživatel nemá přístup -->
        <div
          v-if="!canViewContent"
          class="p-6 rounded-2xl border border-surface-200 dark:border-surface-800 bg-surface-0 dark:bg-surface-900 text-center space-y-3"
        >
          <i class="oi oi-lock text-3xl text-surface-400" />

          <p data-testid="course-content-locked" class="font-semibold">
            {{ t('courses.contentLockedTitle') }}
          </p>

          <p class="text-sm text-surface-500">
            {{ t('courses.contentLockedDescription') }}
          </p>

          <Button
            v-if="authStore.isStudent"
            :label="t('courses.enrollBtn')"
            icon="oi oi-user-plus"
            size="small"
            @click="enrollDialogVisible = true"
          />
        </div>

        <!-- Kurz nemá žádné sekce -->
        <div
          v-else-if="sections.length === 0"
          class="p-8 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 text-center text-surface-500 text-sm"
        >
          {{ t('courses.noSections') }}
        </div>

        <!-- Přístupný obsah kurzu -->
        <div v-else class="space-y-3">
          <CourseSectionItem
            v-for="(section, idx) in sections"
            :key="section.id"
            :section="section"
            :course-id="courseId"
            :initially-expanded="idx === 0"
          />
        </div>
      </section>

    </template>

    <Message v-else severity="error" :closable="false">
      {{ t('courses.courseNotFound') }}
    </Message>

    <!-- Dialog pro zápis -->
    <EnrollDialog
      v-if="authStore.isStudent && courseId > 0"
      v-model:visible="enrollDialogVisible"
      :course-id="course?.id ?? courseId"
      :course-title="course?.title"
      :needs-access-key="null"
    />
  </div>
</template>
