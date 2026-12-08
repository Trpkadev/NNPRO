<script setup lang="ts">
const visible = defineModel<boolean>('visible', { default: false })

const props = defineProps<{
  quiz: Pick<QuizResponseDto, 'id' | 'title'> | null
}>()

const { t } = useI18n()

const attemptsPage = ref(1)

watch(
  () => props.quiz?.id,
  () => {
    attemptsPage.value = 1
  },
)

const {
  data: quizAttemptsResponse,
  isLoading: attemptsLoading,
  isFetching,
  isError,
  error,
  refetch,
} = useQuizAttemptsQuery(
  computed(() => props.quiz?.id ?? 0),
  computed(() => ({ Page: attemptsPage.value, PageSize: 10 })),
  computed(() => visible.value && !!props.quiz),
)

async function handleRefresh() {
  if (isFetching.value) return

  await refetch()
}
</script>

<template>
  <Dialog
    v-model:visible="visible"
    modal
    :header="t('instructor.attemptsDialogTitle', { title: quiz?.title ?? '' })"
    :style="{ width: '44rem', maxWidth: '96vw' }"
  >
    <div class="space-y-4">
      <!-- Manuální obnovení seznamu pokusů -->
      <div class="flex justify-end">
        <Button
          :label="t('common.refresh')"
          icon="oi oi-refresh"
          severity="secondary"
          outlined
          size="small"
          :loading="isFetching"
          :disabled="isFetching || !quiz"
          @click="handleRefresh"
        />
      </div>

      <!-- Chyba při načítání -->
      <Message v-if="isError" severity="error" :closable="false">
        {{ getApiErrorMessage(error) }}
      </Message>

      <!-- Načítání pokusů -->
      <div v-if="attemptsLoading" class="space-y-2">
        <Skeleton v-for="n in 3" :key="n" height="2.75rem" class="rounded-xl" />
      </div>

      <!-- Prázdný seznam -->
      <p
        v-else-if="!isError && (quizAttemptsResponse?.data ?? []).length === 0"
        class="text-sm text-surface-500 text-center py-4"
      >
        {{ t('quizzes.noAttemptsYet') }}
      </p>

      <!-- Seznam pokusů -->
      <DataTable
        v-else-if="!isError"
        :value="quizAttemptsResponse?.data ?? []"
        striped-rows
        responsive-layout="scroll"
      >
        <Column :header="t('instructor.studentIdColumn')">
          <template #body="{ data }">
            <div class="min-w-0">
              <p class="font-medium truncate">{{ data.studentUsername }}</p>
              <p class="text-xs text-surface-500 truncate">{{ data.studentEmail }}</p>
            </div>
          </template>
        </Column>

        <Column :header="t('quizzes.startedAt')">
          <template #body="{ data }">
            {{ formatDateTime(data.startedAtUtc) }}
          </template>
        </Column>

        <Column :header="t('quizzes.submittedAt')">
          <template #body="{ data }">
            {{
              data.submittedAtUtc ? formatDateTime(data.submittedAtUtc) : t('quizzes.inProgress')
            }}
          </template>
        </Column>

        <Column :header="t('quizzes.score')">
          <template #body="{ data }">
            <span class="font-bold"> {{ Math.round(data.scorePercent * 10) / 10 }} % </span>
          </template>
        </Column>

        <Column :header="t('common.actions')">
          <template #body="{ data }">
            <Tag
              :value="data.isPassed ? t('quizzes.passed') : t('quizzes.failed')"
              :severity="data.isPassed ? 'success' : 'danger'"
            />
          </template>
        </Column>
      </DataTable>

      <!-- Stránkování -->
      <PaginationControls
        v-if="!isError && quizAttemptsResponse?.metadata?.pagination"
        :pagination="quizAttemptsResponse.metadata.pagination"
        :loading="attemptsLoading || isFetching"
        @update:page="attemptsPage = $event"
      />
    </div>
  </Dialog>
</template>
