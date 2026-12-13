<script setup lang="ts">
const props = defineProps<{
  section: SectionDetailResponseDto
}>()

const emit = defineEmits<{
  editSection: [section: SectionDetailResponseDto]
  deleteSection: [section: SectionDetailResponseDto]
}>()

const { t } = useI18n()
const confirm = useConfirm()
const toast = useToast()

const deleteLessonMutation = useDeleteLessonMutation()
const deleteQuizMutation = useDeleteQuizMutation()

const lessons = computed(() => [...(props.section.lessons ?? [])].sort((a, b) => a.order - b.order))
const quizzes = computed(() => props.section.quizzes ?? [])

// Stavy modálních dialogů
const lessonDialogVisible = ref(false)
const editingLesson = ref<LessonResponseDto | null>(null)

const attachmentsDialogVisible = ref(false)
const attachmentsTargetLesson = ref<LessonSummaryResponseDto | null>(null)

const quizDialogVisible = ref(false)
const editingQuiz = ref<QuizResponseDto | null>(null)

const questionsDialogVisible = ref(false)
const questionsTargetQuiz = ref<QuizSummaryResponseDto | null>(null)

const attemptsDialogVisible = ref(false)
const attemptsTargetQuiz = ref<QuizSummaryResponseDto | null>(null)

function openAddLesson() {
  editingLesson.value = null
  lessonDialogVisible.value = true
}

async function openEditLesson(lesson: LessonSummaryResponseDto) {
  try {
    editingLesson.value = await lessonsService.getById(lesson.id)
    lessonDialogVisible.value = true
  } catch (err) {
    toast.add({ severity: 'error', summary: getApiErrorMessage(err), life: 4000 })
  }
}

function confirmDeleteLesson(lesson: LessonSummaryResponseDto) {
  confirm.require({
    header: t('common.confirmDeleteTitle'),
    message: t('instructor.deleteLessonConfirm', { title: lesson.title }),
    acceptLabel: t('common.delete'),
    rejectLabel: t('common.cancel'),
    acceptProps: { severity: 'danger' },
    accept: async () => {
      try {
        await deleteLessonMutation.mutateAsync(lesson.id)
      } catch (err) {
        toast.add({ severity: 'error', summary: getApiErrorMessage(err), life: 4000 })
      }
    },
  })
}

function openAddQuiz() {
  editingQuiz.value = null
  quizDialogVisible.value = true
}

async function openEditQuiz(quiz: QuizSummaryResponseDto) {
  try {
    editingQuiz.value = await quizzesService.getById(quiz.id)
    quizDialogVisible.value = true
  } catch (err) {
    toast.add({ severity: 'error', summary: getApiErrorMessage(err), life: 4000 })
  }
}

function confirmDeleteQuiz(quiz: QuizSummaryResponseDto) {
  confirm.require({
    header: t('common.confirmDeleteTitle'),
    message: t('instructor.deleteQuizConfirm', { title: quiz.title }),
    acceptLabel: t('common.delete'),
    rejectLabel: t('common.cancel'),
    acceptProps: { severity: 'danger' },
    accept: async () => {
      try {
        await deleteQuizMutation.mutateAsync(quiz.id)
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
  <div
    class="p-5 rounded-2xl border border-surface-200 dark:border-surface-800 bg-surface-0 dark:bg-surface-900 space-y-4"
  >
    <!-- Hlavička sekce -->
    <div
      class="flex flex-wrap items-center justify-between gap-3 pb-3 border-b border-surface-100 dark:border-surface-800"
    >
      <div class="flex items-center gap-3">
        <span
          class="w-8 h-8 rounded-lg bg-primary/10 text-primary text-xs font-bold flex items-center justify-center"
        >
          {{ section.order }}
        </span>
        <h3 class="font-bold text-base">{{ section.title }}</h3>
      </div>

      <div class="flex flex-wrap items-center gap-2">
        <Button
          :label="t('instructor.addLesson')"
          icon="oi oi-plus"
          size="small"
          severity="secondary"
          outlined
          @click="openAddLesson"
        />
        <Button
          :label="t('instructor.addQuiz')"
          icon="oi oi-question-circle"
          size="small"
          severity="warn"
          outlined
          @click="openAddQuiz"
        />
        <Button
          icon="oi oi-pencil"
          severity="secondary"
          text
          rounded
          size="small"
          :aria-label="t('instructor.editSection')"
          @click="emit('editSection', section)"
        />
        <Button
          icon="oi oi-trash"
          severity="danger"
          text
          rounded
          size="small"
          :aria-label="t('common.delete')"
          @click="emit('deleteSection', section)"
        />
      </div>
    </div>

    <!-- Lekce sekce (souhrny ze SectionDetailResponseDto) -->
    <InstructorSectionLessonsList
      :lessons="lessons"
      @manage-attachments="
        (lesson) => {
          attachmentsTargetLesson = lesson
          attachmentsDialogVisible = true
        }
      "
      @edit="openEditLesson"
      @delete="confirmDeleteLesson"
    />

    <!-- Kvízy sekce -->
    <InstructorSectionQuizzesList
      :quizzes="quizzes"
      @manage-questions="
        (quiz) => {
          questionsTargetQuiz = quiz
          questionsDialogVisible = true
        }
      "
      @view-attempts="
        (quiz) => {
          attemptsTargetQuiz = quiz
          attemptsDialogVisible = true
        }
      "
      @edit="openEditQuiz"
      @delete="confirmDeleteQuiz"
    />

    <!-- Modální dialogy -->
    <LessonFormDialog
      v-model:visible="lessonDialogVisible"
      :section-id="section.id"
      :lesson="editingLesson"
      :default-order="lessons.length + 1"
    />

    <LessonAttachmentsDialog
      v-model:visible="attachmentsDialogVisible"
      :lesson="attachmentsTargetLesson"
    />

    <QuizFormDialog
      v-model:visible="quizDialogVisible"
      :section-id="section.id"
      :quiz="editingQuiz"
    />

    <QuizQuestionsDialog v-model:visible="questionsDialogVisible" :quiz="questionsTargetQuiz" />

    <QuizAttemptsDialog v-model:visible="attemptsDialogVisible" :quiz="attemptsTargetQuiz" />
  </div>
</template>
