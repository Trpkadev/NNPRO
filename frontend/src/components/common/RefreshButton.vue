<script setup lang="ts">
/**
 * Manuální obnovení dat ze serveru.
 * Použití: učitel změní obsah, student si stránku obnoví bez F5.
 */
defineProps<{
  loading?: boolean
  disabled?: boolean
}>()

const emit = defineEmits<{
  refresh: []
}>()

const { t } = useI18n()
</script>

<template>
  <Button
    type="button"
    :label="t('common.refresh')"
    icon="oi oi-refresh"
    severity="secondary"
    outlined
    size="small"
    :loading="!!loading"
    :disabled="!!disabled || !!loading"
    @click="emit('refresh')"
  />
</template>
