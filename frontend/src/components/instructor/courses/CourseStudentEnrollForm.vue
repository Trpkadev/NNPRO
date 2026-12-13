<script setup lang="ts">
const props = defineProps<{
  courseId: number
  enrolledStudentIds: number[]
}>()

const emit = defineEmits<{
  enrolled: []
}>()

const { t } = useI18n()
const toast = useToast()

const studentIdentifier = ref('')
const errorMessage = ref<string | null>(null)
const isSearching = ref(false)
const suggestions = ref<UserResponseDto[]>([])

const forceEnrollMutation = useForceEnrollMutation()

const isEnrolling = computed(() => isSearching.value || forceEnrollMutation.isPending.value)

const isValidIdentifier = computed(
  () => studentIdentifier.value.trim().length > 0 && studentIdentifier.value.trim().length <= 254,
)

async function loadSuggestions() {
  const identifier = studentIdentifier.value.trim()
  suggestions.value = []
  if (identifier.length < 2) return

  const field = identifier.includes('@') ? 'Email' : 'Username'
  try {
    const response = await usersService.searchUsers(field, identifier)
    suggestions.value = (response.data ?? [])
      .filter((user) => String(user.role).toLowerCase() === 'student')
      .slice(0, 8)
  } catch {
    suggestions.value = []
  }
}

const onIdentifierInput = useDebounceFn(() => {
  errorMessage.value = null
  void loadSuggestions()
}, 300)

async function handleForceEnroll(studentId?: number) {
  if (isEnrolling.value) return
  errorMessage.value = null

  isSearching.value = true
  try {
    let id = studentId

    if (!id) {
      if (!isValidIdentifier.value) {
        errorMessage.value = t('instructor.studentIdentifierRequired')
        return
      }

      const identifier = studentIdentifier.value.trim()
      const field = identifier.includes('@') ? 'Email' : 'Username'
      const response = await usersService.searchUsers(field, identifier)
      const matches = (response.data ?? []).filter((user) => {
        const value = field === 'Email' ? user.email : user.username
        return value.toLowerCase() === identifier.toLowerCase()
      })

      if (matches.length !== 1) {
        errorMessage.value =
          matches.length === 0
            ? t('instructor.studentNotFound')
            : t('instructor.studentSearchAmbiguous')
        return
      }

      id = matches[0]!.id
      if (String(matches[0]!.role).toLowerCase() !== 'student') {
        errorMessage.value = t('instructor.userNotStudent')
        return
      }
    }

    if (props.enrolledStudentIds.includes(id)) {
      errorMessage.value = t('instructor.studentAlreadyEnrolled')
      return
    }

    await forceEnrollMutation.mutateAsync({
      courseId: props.courseId,
      studentId: id,
    })

    studentIdentifier.value = ''
    suggestions.value = []

    toast.add({
      severity: 'success',
      summary: t('instructor.studentEnrolledSuccess'),
      life: 3000,
    })

    emit('enrolled')
  } catch (err) {
    errorMessage.value = getApiErrorMessage(err)
  } finally {
    isSearching.value = false
  }
}
</script>

<template>
  <form
    class="p-4 sm:p-5 rounded-2xl bg-surface-0 dark:bg-surface-900 border border-surface-200 dark:border-surface-800 space-y-3"
    @submit.prevent="handleForceEnroll()"
  >
    <div class="flex flex-col sm:flex-row sm:items-end gap-3">
      <div class="flex-1 min-w-0 space-y-2 relative">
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
          @update:model-value="onIdentifierInput"
        />

        <div
          v-if="suggestions.length"
          class="absolute z-10 left-0 right-0 mt-1 rounded-xl border border-surface-200 dark:border-surface-700 bg-surface-0 dark:bg-surface-900 shadow-md overflow-hidden"
        >
          <button
            v-for="user in suggestions"
            :key="user.id"
            type="button"
            class="block w-full text-left px-3 py-2 text-sm hover:bg-surface-100 dark:hover:bg-surface-800"
            :disabled="isEnrolling"
            @click="handleForceEnroll(user.id)"
          >
            {{ user.username }} ({{ user.email }})
          </button>
        </div>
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
</template>
