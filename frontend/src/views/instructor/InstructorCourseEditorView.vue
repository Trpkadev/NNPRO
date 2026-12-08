<script setup lang="ts">
const { t } = useI18n()
const route = useRoute()
const router = useRouter()
const confirm = useConfirm()
const toast = useToast()

const courseId = computed(() => parsePositiveId(route.params.id))

const {
  data: course,
  isLoading: courseLoading,
  isFetching: courseFetching,
  isError: courseError,
  error: courseErrorObj,
  refetch: refetchCourse,
} = useCourseDetailQuery(courseId)

const {
  data: sectionsResponse,
  isLoading: sectionsLoading,
  isFetching: sectionsFetching,
  refetch: refetchSections,
} = useCourseSectionsQuery(courseId, {
  Page: 1,
  PageSize: 50,
  SortBy: 'Order',
  Descending: false,
})

const isRefreshing = computed(() => courseFetching.value || sectionsFetching.value)

async function handleRefresh() {
  await Promise.all([refetchCourse(), refetchSections()])
}

const deleteSectionMutation = useDeleteSectionMutation()

const sections = computed(() =>
  [...(sectionsResponse.value?.data ?? [])].sort((a, b) => a.order - b.order),
)

const activeTab = ref<'curriculum' | 'students' | 'instructors'>('curriculum')
const editCourseDialogVisible = ref(false)
const sectionDialogVisible = ref(false)
const editingSection = ref<SectionDetailResponseDto | null>(null)

function openAddSection() {
  editingSection.value = null
  sectionDialogVisible.value = true
}

function openEditSection(section: SectionDetailResponseDto) {
  editingSection.value = section
  sectionDialogVisible.value = true
}

function confirmDeleteSection(section: SectionDetailResponseDto) {
  confirm.require({
    header: t('common.confirmDeleteTitle'),
    message: t('instructor.deleteSectionConfirm', { title: section.title }),
    acceptLabel: t('common.delete'),
    rejectLabel: t('common.cancel'),
    acceptProps: { severity: 'danger' },
    accept: async () => {
      try {
        await deleteSectionMutation.mutateAsync(section.id)
      } catch (err) {
        toast.add({
          severity: 'error',
          summary: getApiErrorMessage(err, t('instructor.deleteHasAttemptsError')),
          life: 4000,
        })
      }
    },
  })
}
</script>

<template>
  <div class="space-y-6">
    <!-- Horní lišta -->
    <div class="flex flex-wrap items-center justify-between gap-3">
      <Button
        :label="t('common.back')"
        icon="oi oi-arrow-left"
        severity="secondary"
        text
        size="small"
        @click="router.push({ name: 'instructor-dashboard' })"
      />

      <div class="flex items-center gap-2">
        <RefreshButton
          v-if="courseId > 0"
          :loading="isRefreshing"
          @refresh="handleRefresh"
        />

        <Button
          :label="t('courses.openCourse')"
          icon="oi oi-eye"
          severity="secondary"
          outlined
          size="small"
          @click="router.push({ name: 'course-detail', params: { id: courseId } })"
        />

        <Button
          :label="t('instructor.editCourse')"
          icon="oi oi-pencil"
          severity="secondary"
          outlined
          size="small"
          @click="editCourseDialogVisible = true"
        />
      </div>
    </div>

    <div v-if="courseLoading" class="space-y-4">
      <Skeleton height="6rem" class="rounded-2xl" />
      <Skeleton height="16rem" class="rounded-2xl" />
    </div>

    <Message v-else-if="courseError" severity="error" :closable="false">
      {{ getApiErrorMessage(courseErrorObj) }}
    </Message>

    <template v-else-if="course">
      <!-- Záhlaví kurzu -->
      <div
        class="p-6 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 space-y-4"
      >
        <div>
          <h2 class="text-2xl font-bold">{{ course.title }}</h2>
          <p class="text-sm text-surface-600 dark:text-surface-400 mt-1">
            {{ course.description }}
          </p>
        </div>

        <!-- Záložky -->
        <div
          class="flex flex-wrap items-center justify-between gap-3 pt-4 border-t border-surface-100 dark:border-surface-800"
        >
          <div class="flex flex-wrap items-center gap-2">
            <Button
              :label="t('instructor.tabCurriculum')"
              icon="oi oi-list"
              size="small"
              :severity="activeTab === 'curriculum' ? 'primary' : 'secondary'"
              :outlined="activeTab !== 'curriculum'"
              @click="activeTab = 'curriculum'"
            />

            <Button
              :label="t('instructor.tabStudents')"
              icon="oi oi-users"
              size="small"
              :severity="activeTab === 'students' ? 'primary' : 'secondary'"
              :outlined="activeTab !== 'students'"
              @click="activeTab = 'students'"
            />

            <Button
              :label="t('instructor.tabInstructors')"
              icon="oi oi-briefcase"
              size="small"
              :severity="activeTab === 'instructors' ? 'primary' : 'secondary'"
              :outlined="activeTab !== 'instructors'"
              @click="activeTab = 'instructors'"
            />
          </div>

          <Button
            v-if="activeTab === 'curriculum'"
            :label="t('instructor.addSection')"
            icon="oi oi-plus"
            size="small"
            @click="openAddSection"
          />
        </div>
      </div>

      <!-- Záložka 1: Struktura kurzu -->
      <div v-if="activeTab === 'curriculum'" class="space-y-4">
        <div v-if="sectionsLoading" class="space-y-3">
          <Skeleton v-for="n in 2" :key="n" height="8rem" class="rounded-2xl" />
        </div>

        <div
          v-else-if="sections.length === 0"
          class="p-8 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 text-center space-y-3"
        >
          <p class="text-sm text-surface-500">{{ t('courses.noSections') }}</p>
          <Button
            :label="t('instructor.addSection')"
            icon="oi oi-plus"
            size="small"
            @click="openAddSection"
          />
        </div>

        <div v-else class="space-y-4">
          <InstructorSectionPanel
            v-for="section in sections"
            :key="section.id"
            :section="section"
            @edit-section="openEditSection"
            @delete-section="confirmDeleteSection"
          />
        </div>
      </div>

      <!-- Záložka 2: Studenti -->
      <CourseStudentsManager v-else-if="activeTab === 'students'" :course-id="courseId" />

      <!-- Záložka 3: Lektoři -->
      <CourseInstructorsManager v-else :course-id="courseId" />

      <CourseFormDialog v-model:visible="editCourseDialogVisible" :course="course" />

      <SectionFormDialog
        v-model:visible="sectionDialogVisible"
        :course-id="courseId"
        :section="editingSection"
        :default-order="sections.length + 1"
      />
    </template>
  </div>
</template>
