<script setup lang="ts">
const props = defineProps<{
  password: string
}>()

const { t } = useI18n()

const score = computed(() => {
  const value = props.password

  if (!value) return 0

  let result = 0

  if (value.length < 8) return result
  if (value.length >= 8) result++
  if (value.length >= 12) result++
  if (/[a-zA-Z]/.test(value) && /[0-9]/.test(value)) result++
  if (/[^a-zA-Z0-9]/.test(value)) result++

  return result
})

const strengthLabel = computed(() => {
  if (score.value <= 1) return t('passwordStrength.weak')
  if (score.value === 2) return t('passwordStrength.medium')
  if (score.value === 3) return t('passwordStrength.strong')
  return t('passwordStrength.veryStrong')
})

const strengthColor = computed(() => {
  if (score.value <= 1) return 'bg-red-500'
  if (score.value === 2) return 'bg-amber-500'
  return 'bg-emerald-500'
})
</script>

<template>
  <div v-if="password" class="space-y-2 pt-1">
    <div class="flex gap-1" aria-hidden="true">
      <div
        v-for="level in 4"
        :key="level"
        class="h-1.5 flex-1 rounded-full"
        :class="level <= score ? strengthColor : 'bg-surface-200 dark:bg-surface-700'"
      />
    </div>

    <p class="text-xs text-surface-500 dark:text-surface-400" aria-live="polite">
      {{ t('passwordStrength.label') }}:
      <span class="font-semibold">{{ strengthLabel }}</span>
    </p>

    <p class="text-xs text-surface-500 dark:text-surface-400">
      {{ t('passwordStrength.hint') }}
    </p>
  </div>
</template>
