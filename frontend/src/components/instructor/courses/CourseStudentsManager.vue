<script setup lang="ts">
const props = defineProps<{
  courseId: number
}>()

const { t } = useI18n()
const confirm = useConfirm()
const toast = useToast()

const page = ref(1)
const removeErrorMessage = ref<string | null>(null)

const {
  data: enrollmentsResponse,
  isLoading,
  isFetching,
  isError,
  error,
  refetch,
} = useCourseEnrollmentsQuery(
  computed(() => props.courseId),
  computed(() => ({ Page: page.value, PageSize: 15 })),
)

const removeStudentMutation = useRemoveStudentEnrollmentMutation()

const students = computed(() => enrollmentsResponse.value?.data ?? [])
const enrolledStudentIds = computed(() => students.value.map((item) => item.id))
const pagination = computed(() => enrollmentsResponse.value?.metadata?.pagination ?? null)

const removingStudentId = ref<number | null>(null)
const isRemoving = computed(() => removeStudentMutation.isPending.value)

async function handleRefresh() {
  if (isFetching.value) return
  removeErrorMessage.value = null
  await refetch()
}

function confirmRemoveStudent(student: EnrolledStudentResponseDto) {
  if (isRemoving.value) return
  removeErrorMessage.value = null

  confirm.require({
    header: t('common.confirmDeleteTitle'),
    message: t('instructor.removeStudentConfirm', { username: student.username }),
    acceptLabel: t('common.delete'),
    rejectLabel: t('common.cancel'),
    acceptProps: { severity: 'danger' },
    accept: async () => {
      if (isRemoving.value) return
      removingStudentId.value = student.id
      try {
        await removeStudentMutation.mutateAsync({
          courseId: props.courseId,
          studentId: student.id,
        })
        toast.add({
          severity: 'info',
          summary: t('instructor.studentRemovedSuccess'),
          life: 3000,
        })
      } catch (err) {
        removeErrorMessage.value = getApiErrorMessage(err)
      } finally {
        removingStudentId.value = null
      }
    },
  })
}
</script>

<template>
  <div class="space-y-5">
    <CourseStudentEnrollForm
      :course-id="courseId"
      :enrolled-student-ids="enrolledStudentIds"
      @enrolled="page = 1"
    />

    <div
      class="rounded-2xl border border-surface-200 dark:border-surface-800 bg-surface-0 dark:bg-surface-900 overflow-hidden p-4 sm:p-5 space-y-4"
    >
      <div class="flex flex-wrap items-center justify-between gap-3">
        <h3 class="font-bold text-base">
          {{ t('instructor.enrolledStudentsTitle') }}
        </h3>

        <RefreshButton :loading="isFetching" @refresh="handleRefresh" />
      </div>

      <Message v-if="removeErrorMessage" severity="error" :closable="false">
        {{ removeErrorMessage }}
      </Message>

      <Message v-if="isError" severity="error" :closable="false">
        {{ getApiErrorMessage(error) }}
      </Message>

      <div v-if="isLoading" class="space-y-2">
        <Skeleton v-for="n in 4" :key="n" height="3rem" class="rounded-xl" />
      </div>

      <p
        v-else-if="!isError && students.length === 0"
        class="text-sm text-surface-500 text-center py-6"
      >
        {{ t('instructor.noEnrolledStudents') }}
      </p>

      <div v-else-if="!isError" class="min-w-0 overflow-x-auto">
        <DataTable :value="students" striped-rows responsive-layout="scroll" class="min-w-[520px]">
          <Column field="username" :header="t('admin.username')" />
          <Column field="email" :header="t('admin.email')" />
          <Column :header="t('instructor.enrolledAt')">
            <template #body="{ data }">
              {{ formatDateTime(data.enrolledAtUtc) }}
            </template>
          </Column>
          <Column :header="t('instructor.studentProgress')">
            <template #body="{ data }">
              {{ data.completedLessons }}/{{ data.totalLessons }} ({{
                Math.round(Number(data.progressPercent))
              }}%)
            </template>
          </Column>
          <Column :header="t('common.actions')">
            <template #body="{ data }">
              <Button
                icon="oi oi-trash"
                severity="danger"
                text
                rounded
                size="small"
                :aria-label="t('common.delete')"
                :disabled="isRemoving"
                :loading="isRemoving && removingStudentId === data.id"
                @click="confirmRemoveStudent(data)"
              />
            </template>
          </Column>
        </DataTable>
      </div>

      <PaginationControls
        v-if="!isError && pagination"
        :pagination="pagination"
        :loading="isLoading"
        @update:page="page = $event"
      />
    </div>
  </div>
</template>
