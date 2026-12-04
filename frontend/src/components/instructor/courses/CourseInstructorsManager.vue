<script setup lang="ts">
const props = defineProps<{
  courseId: number
}>()

const { t } = useI18n()
const confirm = useConfirm()
const toast = useToast()

const instructorIdentifier = ref('')
const instructorError = ref<string | null>(null)
const isSearching = ref(false)
const removingInstructorId = ref<number | null>(null)

const {
  data: instructorsResponse,
  isLoading: instructorsLoading,
  isFetching: instructorsFetching,
  isError: instructorsError,
  error: instructorsErrorObj,
  refetch: refetchInstructors,
} = useCourseInstructorsQuery(
  computed(() => props.courseId),
  { Page: 1, PageSize: 100 },
)

const updateInstructorsMutation = useUpdateCourseInstructorsMutation()

const instructors = computed(() => instructorsResponse.value?.data ?? [])
const isSaving = computed(() => isSearching.value || updateInstructorsMutation.isPending.value)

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
  if (isSaving.value) return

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

    const matches = (response.data ?? []).filter((user) => {
      const value = field === 'Email' ? user.email : user.username
      return value.toLowerCase() === identifier.toLowerCase()
    })

    if (matches.length === 0) {
      const totalItems = response.metadata?.pagination?.totalItems ?? response.data.length
      instructorError.value =
        totalItems > response.data.length
          ? t('instructor.studentSearchTooManyResults')
          : t('instructor.instructorNotFound')
      return
    }

    if (matches.length > 1) {
      instructorError.value = t('instructor.studentSearchAmbiguous')
      return
    }

    const user = matches[0]!

    if (user.role !== UserRoles.Instructor && user.role !== UserRoles.Admin) {
      instructorError.value = t('instructor.userNotInstructor')
      return
    }

    const currentIds = await getCurrentInstructorIds()

    if (currentIds.includes(user.id)) {
      instructorError.value = t('instructor.instructorAlreadyAssigned')
      return
    }

    await updateInstructorsMutation.mutateAsync({
      courseId: props.courseId,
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
  if (isSaving.value) return

  confirm.require({
    header: t('common.confirmDeleteTitle'),
    message: t('instructor.removeInstructorConfirm', {
      username: instructor.username,
    }),
    acceptLabel: t('common.delete'),
    rejectLabel: t('common.cancel'),
    acceptProps: { severity: 'danger' },
    accept: async () => {
      if (isSaving.value) return

      instructorError.value = null
      removingInstructorId.value = instructor.id

      try {
        const currentIds = await getCurrentInstructorIds()

        if (!currentIds.includes(instructor.id)) return

        await updateInstructorsMutation.mutateAsync({
          courseId: props.courseId,
          instructorIds: currentIds.filter((id) => id !== instructor.id),
        })

        toast.add({
          severity: 'success',
          summary: t('instructor.instructorRemovedSuccess'),
          life: 3000,
        })
      } catch (err) {
        instructorError.value = getApiErrorMessage(err)
      } finally {
        removingInstructorId.value = null
      }
    },
  })
}
</script>

<template>
  <div class="space-y-4">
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
          :maxlength="254"
          autocomplete="off"
          class="flex-1"
          size="small"
          :disabled="isSaving"
          @update:model-value="instructorError = null"
        />

        <Button
          type="submit"
          :label="t('instructor.addInstructorBtn')"
          icon="oi oi-plus"
          size="small"
          :loading="isSaving && removingInstructorId === null"
          :disabled="!instructorIdentifier.trim() || isSaving"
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
          :disabled="instructorsFetching"
          @click="refetchInstructors()"
        />
      </div>

      <Message v-if="instructorsError" severity="error" :closable="false">
        {{ getApiErrorMessage(instructorsErrorObj) }}
      </Message>

      <div v-if="instructorsLoading" class="space-y-2">
        <Skeleton v-for="n in 2" :key="n" height="3rem" />
      </div>

      <p v-else-if="!instructorsError && instructors.length === 0" class="text-sm text-surface-500">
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
            :loading="removingInstructorId === instructor.id"
            :disabled="isSaving"
            @click="confirmRemoveInstructor(instructor)"
          />
        </div>
      </div>
    </div>
  </div>
</template>
