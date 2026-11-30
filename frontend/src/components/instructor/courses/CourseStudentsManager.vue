<script setup lang="ts">
import { useConfirm } from 'openvue/useconfirm'
import { useToast } from 'openvue/usetoast'
import { getApiErrorMessage } from '@/services/api'
import { usersService } from '@/services/users.service'
import type { UserResponseDto } from '@/types/api'

const props = defineProps<{
  courseId: number
}>()

const { t } = useI18n()
const confirm = useConfirm()
const toast = useToast()

const page = ref(1)
const studentIdentifier = ref('')
const errorMessage = ref<string | null>(null)
const isSearching = ref(false)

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

const forceEnrollMutation = useForceEnrollMutation()
const removeStudentMutation = useRemoveStudentEnrollmentMutation()

const students = computed(() => enrollmentsResponse.value?.data ?? [])
const pagination = computed(() => enrollmentsResponse.value?.metadata?.pagination ?? null)

const isEnrolling = computed(() => isSearching.value || forceEnrollMutation.isPending.value)
const removingStudentId = ref<number | null>(null)
const isRemoving = computed(() => removeStudentMutation.isPending.value)

const isValidIdentifier = computed(
  () => studentIdentifier.value.trim().length > 0 && studentIdentifier.value.trim().length <= 254,
)

async function handleForceEnroll() {
  if (isEnrolling.value) return

  errorMessage.value = null

  if (!isValidIdentifier.value) {
    errorMessage.value = t('instructor.studentIdentifierRequired')
    return
  }

  const identifier = studentIdentifier.value.trim()
  const field = identifier.includes('@') ? 'Email' : 'Username'

  isSearching.value = true

  try {
    const response = await usersService.searchUsers(field, identifier)

    // Backend vyhledává podřetězce, proto ověříme přesnou shodu.
    const matches = (response.data ?? []).filter((user) => {
      const value = field === 'Email' ? user.email : user.username

      return value.toLowerCase() === identifier.toLowerCase()
    })

    if (matches.length === 0) {
      const totalItems = response.metadata?.pagination?.totalItems ?? response.data.length

      errorMessage.value =
        totalItems > response.data.length
          ? t('instructor.studentSearchTooManyResults')
          : t('instructor.studentNotFound')
      return
    }

    if (matches.length > 1) {
      errorMessage.value = t('instructor.studentSearchAmbiguous')
      return
    }

    const student = matches[0]!

    if (student.role.toLowerCase() !== 'student') {
      errorMessage.value = t('instructor.userNotStudent')
      return
    }

    if (students.value.some((item) => item.id === student.id)) {
      errorMessage.value = t('instructor.studentAlreadyEnrolled')
      return
    }

    await forceEnrollMutation.mutateAsync({
      courseId: props.courseId,
      studentId: student.id,
    })

    studentIdentifier.value = ''
    page.value = 1

    toast.add({
      severity: 'success',
      summary: t('instructor.studentEnrolledSuccess'),
      life: 3000,
    })
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err)
  } finally {
    isSearching.value = false
  }
}

async function handleRefresh() {
  if (isFetching.value) return

  errorMessage.value = null
  await refetch()
}

function confirmRemoveStudent(student: UserResponseDto) {
  if (isRemoving.value) return

  errorMessage.value = null

  confirm.require({
    header: t('common.confirmDeleteTitle'),
    message: t('instructor.removeStudentConfirm', {
      username: student.username,
    }),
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
        errorMessage.value = getApiErrorMessage(err)
      } finally {
        removingStudentId.value = null
      }
    },
  })
}
</script>

<template>
  <div class="space-y-5">
    <!-- Manuální zápis studenta -->
    <form
      class="p-4 sm:p-5 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 space-y-3"
      @submit.prevent="handleForceEnroll"
    >
      <div class="flex flex-col sm:flex-row sm:items-end gap-3">
        <div class="flex-1 min-w-0 space-y-2">
          <label for="force-enroll-student" class="block text-sm font-medium">
            {{ t('instructor.forceEnrollLabel') }}
          </label>

          <InputText
            id="force-enroll-student"
            v-model="studentIdentifier"
            :placeholder="t('instructor.forceEnrollPlaceholder')"
            :maxlength="254"
            size="small"
            class="w-full"
            :disabled="isEnrolling"
            autocomplete="off"
            @update:model-value="errorMessage = null"
          />
        </div>

        <Button
          type="submit"
          :label="t('instructor.forceEnrollBtn')"
          icon="oi oi-user-plus"
          size="small"
          class="w-full sm:w-auto justify-center"
          :loading="isEnrolling"
          :disabled="!isValidIdentifier || isEnrolling"
        />
      </div>

      <p class="text-xs text-surface-500">
        {{ t('instructor.forceEnrollHint') }}
      </p>

      <Message v-if="errorMessage" severity="error" :closable="false">
        {{ errorMessage }}
      </Message>
    </form>

    <!-- Seznam zapsaných studentů -->
    <div
      class="rounded-2xl border border-surface-200 dark:border-surface-800 bg-surface-0 dark:bg-surface-900 overflow-hidden p-4 sm:p-5 space-y-4"
    >
      <div class="flex flex-wrap items-center justify-between gap-3">
        <h3 class="font-bold text-base">
          {{ t('instructor.enrolledStudentsTitle') }}
        </h3>

        <Button
          :label="t('common.refresh')"
          icon="oi oi-refresh"
          severity="secondary"
          outlined
          size="small"
          :loading="isFetching"
          :disabled="isFetching"
          @click="handleRefresh"
        />
      </div>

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
        <DataTable :value="students" striped-rows responsive-layout="scroll" class="min-w-[420px]">
          <Column field="username" :header="t('admin.username')" />

          <Column field="email" :header="t('admin.email')" />

          <Column field="role" :header="t('admin.role')">
            <template #body="{ data }">
              <Tag :value="data.role" severity="info" />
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
