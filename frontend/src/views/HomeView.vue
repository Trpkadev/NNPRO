<script setup lang="ts">
const { t } = useI18n()
const router = useRouter()
const authStore = useAuthStore()

// Jen pro statistiky v banneru (katalog už používá thumbnail.isEnrolled)
const { data: myCoursesAllResponse } = useMyCoursesQuery({ Page: 1, PageSize: 100 })

const enrolledCoursesCount = computed(() => myCoursesAllResponse.value?.data?.length ?? 0)
const completedLessonsTotal = computed(() =>
  (myCoursesAllResponse.value?.data ?? []).reduce(
    (sum, course) => sum + (course.completedLessons ?? 0),
    0,
  ),
)

const enrollDialogVisible = ref(false)

const enrollTargetCourse = ref<{
  id: number
  title: string
  needsAccessKey: boolean
} | null>(null)

function openEnrollDialog(course: { id: number; title: string; needsAccessKey: boolean }) {
  enrollTargetCourse.value = course
  enrollDialogVisible.value = true
}
</script>

<template>
  <div class="space-y-8">
    <!-- Uvítací přehledový banner -->
    <div
      data-testid="home-welcome"
      class="p-6 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 flex flex-col lg:flex-row lg:items-center justify-between gap-6 shadow-xs"
    >
      <div class="space-y-1.5">
        <div class="flex items-center gap-2">
          <h1 data-testid="home-username" class="text-2xl font-bold">
            {{ t('welcome') }}, {{ authStore.user?.username }}!
          </h1>
        </div>
        <p class="text-sm text-surface-600 dark:text-surface-400">
          {{ t('app.subtitle') }} &bull;
          <span>
            {{ t('admin.enrollmentsCount') }}:
            <strong class="text-surface-900 dark:text-surface-0">{{ enrolledCoursesCount }}</strong>
          </span>
          &bull;
          <span>
            {{ t('lessons.completed') }}:
            <strong class="text-primary">{{ completedLessonsTotal }}</strong>
          </span>
        </p>
      </div>

      <div class="flex flex-wrap items-center gap-2">
        <Button
          :label="t('nav.profile')"
          icon="oi oi-user"
          severity="secondary"
          outlined
          size="small"
          @click="router.push({ name: 'profile' })"
        />

        <RoleGuard :roles="[UserRoles.Instructor, UserRoles.Admin]">
          <Button
            data-testid="nav-instructor"
            :label="t('nav.instructorZone')"
            icon="oi oi-briefcase"
            severity="warn"
            outlined
            size="small"
            @click="router.push({ name: 'instructor-dashboard' })"
          />
        </RoleGuard>

        <RoleGuard :roles="[UserRoles.Admin]">
          <Button
            data-testid="nav-admin"
            :label="t('nav.adminZone')"
            icon="oi oi-shield"
            severity="danger"
            outlined
            size="small"
            @click="router.push({ name: 'admin-dashboard' })"
          />
        </RoleGuard>
      </div>
    </div>

    <!-- Sekce: Moje zapsané kurzy -->
    <MyCoursesSection />

    <!-- Sekce: Katalog všech kurzů (vyhledávání, řazení, infinite scroll) -->
    <CourseCatalogSection
      :can-enroll-as-student="authStore.isStudent"
      @request-enroll="openEnrollDialog"
    />

    <!-- Dialog pro zápis do kurzu (veřejný i s přístupovým klíčem) -->
    <EnrollDialog
      v-model:visible="enrollDialogVisible"
      :course-id="enrollTargetCourse?.id ?? null"
      :course-title="enrollTargetCourse?.title"
      :needs-access-key="enrollTargetCourse?.needsAccessKey ?? false"
      @enrolled="(id: number) => router.push({ name: 'course-detail', params: { id } })"
    />
  </div>
</template>
