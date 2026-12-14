<script setup lang="ts">
const content = defineModel<string>({ default: '' })

const { t } = useI18n()
</script>

<template>
  <div class="space-y-2">
    <div class="block text-sm font-medium">
      {{ t('instructor.lessonContentLabel') }}
    </div>

    <Editor v-model="content" editor-style="height: 260px" class="w-full">
      <template #toolbar>
        <span class="ql-formats">
          <select class="ql-header" aria-label="Heading">
            <option value="1"></option>
            <option value="2"></option>
            <option selected></option>
          </select>
        </span>

        <span class="ql-formats">
          <button type="button" class="ql-bold" aria-label="Bold"></button>
          <button type="button" class="ql-italic" aria-label="Italic"></button>
          <button type="button" class="ql-underline" aria-label="Underline"></button>
        </span>

        <span class="ql-formats">
          <button type="button" class="ql-list" value="ordered" aria-label="Ordered list"></button>
          <button type="button" class="ql-list" value="bullet" aria-label="Bullet list"></button>
        </span>

        <span class="ql-formats">
          <button type="button" class="ql-link" aria-label="Link"></button>
          <button type="button" class="ql-video" aria-label="Video"></button>
          <button type="button" class="ql-clean" aria-label="Remove formatting"></button>
        </span>
      </template>
    </Editor>
  </div>
</template>
