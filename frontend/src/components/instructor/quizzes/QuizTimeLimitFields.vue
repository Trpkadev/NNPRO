<script setup lang="ts">
const hours = defineModel<number | null>('hours', { default: null })
const minutes = defineModel<number | null>('minutes', { default: null })
const seconds = defineModel<number | null>('seconds', { default: null })

const { t } = useI18n()
</script>

<template>
  <div class="space-y-2">
    <label class="block text-sm font-medium">
      {{ t('instructor.quizTimeLimitLabel') }}
    </label>

    <div class="grid grid-cols-1 sm:grid-cols-3 gap-4">
      <div class="space-y-2 min-w-0">
        <label for="quiz-hours-input" class="block text-sm">
          {{ t('instructor.quizTimeLimitHours') }}
        </label>

        <InputNumber
          input-id="quiz-hours-input"
          v-model="hours"
          :min="0"
          :max="24"
          :max-fraction-digits="0"
          class="w-full"
          :input-style="{ width: '100%' }"
        />
      </div>

      <div class="space-y-2 min-w-0">
        <label for="quiz-minutes-input" class="block text-sm">
          {{ t('instructor.quizTimeLimitMinutes') }}
        </label>

        <InputNumber
          input-id="quiz-minutes-input"
          v-model="minutes"
          :min="0"
          :max="59"
          :max-fraction-digits="0"
          class="w-full"
          :input-style="{ width: '100%' }"
        />
      </div>

      <div class="space-y-2 min-w-0">
        <label for="quiz-seconds-input" class="block text-sm">
          {{ t('instructor.quizTimeLimitSeconds') }}
        </label>

        <InputNumber
          input-id="quiz-seconds-input"
          v-model="seconds"
          :min="0"
          :max="59"
          :max-fraction-digits="0"
          class="w-full"
          :input-style="{ width: '100%' }"
        />
      </div>
    </div>

    <small class="text-surface-500">
      {{ t('instructor.quizTimeLimitHint') }}
    </small>
  </div>
</template>
