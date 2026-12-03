<script setup lang="ts">
import { useUpdateCourseInstructorsMutation } from '@/composables/useCoursesQueries'
const { t } = useI18n()
const route = useRoute()
const router = useRouter()
const confirm = useConfirm()
const toast = useToast()

const courseId = computed(() => Number(route.params.id))

const {
  data: course,
  isLoading: courseLoading,
  isError: courseError,
  error: courseErrorObj,
} = useCourseDetailQuery(courseId)

const { data: sectionsResponse, isLoading: sectionsLoading } = useCourseSectionsQuery(courseId, {
  Page: 1,
  PageSize: 50,
  SortBy: 'Order',
  Descending: false,
})

const deleteSectionMutation = useDeleteSectionMutation()

const sections = computed(() =>
  [...(sectionsResponse.value?.data ?? [])].sort((a, b) => a.order - b.order),
)

const activeTab = ref<'curriculum' | 'students' | 'instructors'>('curriculum')
const editCourseDialogVisible = ref(false)
const sectionDialogVisible = ref(false)
const editingSection = ref<SectionResponseDto | null>(null)

// Správa lektorů
const instructorIdentifier = ref('')
const instructorError = ref<string | null>(null)
const isSearching = ref(false)

const {
  data: instructorsResponse,
  isLoading: instructorsLoading,
  isFetching: instructorsFetching,
  isError: instructorsError,
  error: instructorsErrorObj,
  refetch: refetchInstructors,
} = useCourseInstructorsQuery(
  courseId,
  { Page: 1, PageSize: 100 },
  computed(() => activeTab.value === 'instructors'),
)

const updateInstructorsMutation = useUpdateCourseInstructorsMutation()

const instructors = computed(() => instructorsResponse.value?.data ?? [])
const isSavingInstructor = computed(
  () => isSearching.value || updateInstructorsMutation.isPending.value,
)

function openAddSection() {
  editingSection.value = null
  sectionDialogVisible.value = true
}

function openEditSection(section: SectionResponseDto) {
  editingSection.value = section
  sectionDialogVisible.value = true
}

function confirmDeleteSection(section: SectionResponseDto) {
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
        toast.add({ severity: 'error', summary: getApiErrorMessage(err), life: 4000 })
      }
    },
  })
}

async function getCurrentInstructorIds(): Promise<number[]> {
  const result = await refetchInstructors()

  if (result.isError || !result.data) {
    throw new Error(t('instructor.instructorsLoadError'))
  }

  const pagination = result.data.metadata?.pagination

  if (!pagination || pagination.hasNextPage) {
    throw new Error(t('instructor.instructorsTooMany'))
  }

  return result.data.data.map((instructor) => instructor.id)
}

async function handleAddInstructor() {
  if (isSavingInstructor.value) return

  instructorError.value = null
  const identifier = instructorIdentifier.value.trim()

  if (!identifier || identifier.length > 254) {
    instructorError.value = t('validation.required')
    return
  }

  isSearching.value = true

  try {
    const field = identifier.includes('@') ? 'Email' : 'Username'
    const response = await usersService.searchUsers(field, identifier)

    const matches = response.data.filter((user) => {
      const value = field === 'Email' ? user.email : user.username
      return value.toLowerCase() === identifier.toLowerCase()
    })

    if (matches.length !== 1) {
      instructorError.value = t('instructor.instructorNotFound')
      return
    }

    const user = matches[0]!

    if (!['Instructor', 'Admin'].includes(user.role)) {
      instructorError.value = t('instructor.userNotInstructor')
      return
    }

    const currentIds = await getCurrentInstructorIds()

    if (currentIds.includes(user.id)) {
      instructorError.value = t('instructor.instructorAlreadyAssigned')
      return
    }

    await updateInstructorsMutation.mutateAsync({
      courseId: courseId.value,
      instructorIds: [...currentIds, user.id],
    })

    instructorIdentifier.value = ''

    toast.add({
      severity: 'success',
      summary: t('instructor.instructorAddedSuccess'),
      life: 3000,
    })
  } catch (err) {
    instructorError.value = getApiErrorMessage(err)
  } finally {
    isSearching.value = false
  }
}

function confirmRemoveInstructor(instructor: CourseInstructorResponseDto) {
  if (isSavingInstructor.value) return

  confirm.require({
    header: t('common.confirmDeleteTitle'),
    message: t('instructor.removeInstructorConfirm', {
      username: instructor.username,
    }),
    acceptLabel: t('common.delete'),
    rejectLabel: t('common.cancel'),
    acceptProps: { severity: 'danger' },
    accept: async () => {
      if (isSavingInstructor.value) return

      instructorError.value = null

      try {
        const currentIds = await getCurrentInstructorIds()

        if (!currentIds.includes(instructor.id)) return

        await updateInstructorsMutation.mutateAsync({
          courseId: courseId.value,
          instructorIds: currentIds.filter((id) => id !== instructor.id),
        })

        toast.add({
          severity: 'success',
          summary: t('instructor.instructorRemovedSuccess'),
          life: 3000,
        })
      } catch (err) {
        instructorError.value = getApiErrorMessage(err)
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
              icon="oi oi-users"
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
      <div v-else class="space-y-4">
        <div
          class="p-5 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 space-y-4"
        >
          <h3 class="font-bold">
            {{ t('instructor.manageInstructorsTitle') }}
          </h3>

          <Message v-if="instructorError" severity="error" :closable="false">
            {{ instructorError }}
          </Message>

          <form class="flex flex-col sm:flex-row gap-3" @submit.prevent="handleAddInstructor">
            <InputText
              v-model="instructorIdentifier"
              :placeholder="t('instructor.instructorIdentifierPlaceholder')"
              class="flex-1"
              size="small"
              :disabled="isSavingInstructor"
            />

            <Button
              type="submit"
              :label="t('instructor.addInstructorBtn')"
              icon="oi oi-plus"
              size="small"
              :loading="isSavingInstructor"
              :disabled="!instructorIdentifier.trim() || isSavingInstructor"
            />
          </form>

          <p class="text-xs text-surface-500">
            {{ t('instructor.instructorIdentifierHint') }}
          </p>
        </div>

        <div
          class="p-5 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 space-y-4"
        >
          <div class="flex items-center justify-between gap-3">
            <h3 class="font-bold">
              {{ t('instructor.assignedInstructorsTitle') }}
            </h3>

            <Button
              icon="oi oi-refresh"
              severity="secondary"
              text
              size="small"
              :aria-label="t('instructor.refreshInstructors')"
              :loading="instructorsFetching"
              @click="refetchInstructors()"
            />
          </div>

          <Message v-if="instructorsError" severity="error" :closable="false">
            {{ getApiErrorMessage(instructorsErrorObj) }}
          </Message>

          <div v-if="instructorsLoading" class="space-y-2">
            <Skeleton v-for="n in 2" :key="n" height="3rem" />
          </div>

          <p
            v-else-if="!instructorsError && instructors.length === 0"
            class="text-sm text-surface-500"
          >
            {{ t('instructor.noAssignedInstructors') }}
          </p>

          <div v-else-if="!instructorsError" class="space-y-2">
            <div
              v-for="instructor in instructors"
              :key="instructor.id"
              class="flex items-center justify-between gap-3 p-3 rounded-xl border border-surface-200 dark:border-surface-800"
            >
              <div class="min-w-0">
                <p class="font-medium text-sm truncate">
                  {{ instructor.username }}
                </p>
                <p class="text-xs text-surface-500">ID: {{ instructor.id }}</p>
              </div>

              <Button
                icon="oi oi-trash"
                severity="danger"
                text
                rounded
                size="small"
                :aria-label="t('common.delete')"
                :disabled="isSavingInstructor"
                @click="confirmRemoveInstructor(instructor)"
              />
            </div>
          </div>
        </div>
      </div>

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
