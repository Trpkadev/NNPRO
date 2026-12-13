import { globalIgnores } from 'eslint/config'
import { defineConfigWithVueTs, vueTsConfigs } from '@vue/eslint-config-typescript'
import pluginVue from 'eslint-plugin-vue'
import pluginVitest from '@vitest/eslint-plugin'
import pluginOxlint from 'eslint-plugin-oxlint'
import skipFormatting from 'eslint-config-prettier/flat'
import vueI18n from '@intlify/eslint-plugin-vue-i18n'

import fs from 'node:fs'
import type { Linter } from 'eslint'

const autoImportPath = new URL('./.eslintrc-auto-import.json', import.meta.url)
const autoImportGlobals = fs.existsSync(autoImportPath)
  ? JSON.parse(fs.readFileSync(autoImportPath, 'utf-8'))
  : { globals: {} }

// To allow more languages other than `ts` in `.vue` files, uncomment the following lines:
// import { configureVueProject } from '@vue/eslint-config-typescript'
// configureVueProject({ scriptLangs: ['ts', 'tsx'] })
// More info at https://github.com/vuejs/eslint-config-typescript/#advanced-setup

export default defineConfigWithVueTs(
  {
    name: 'app/files-to-lint',
    files: ['**/*.{vue,ts,mts,tsx}'],
  },

  globalIgnores([
    '**/dist/**',
    '**/dist-ssr/**',
    '**/coverage/**',
    '**/android/**',
    '**/ios/**',
    'src/auto-imports.d.ts',
    'src/components.d.ts',
    'playwright-report/**',
  ]),

  {
    name: 'app/auto-imports',
    languageOptions: {
      globals: {
        ...autoImportGlobals.globals,
      },
    },
  },

  ...pluginVue.configs['flat/essential'],
  vueTsConfigs.recommended,

  {
    ...pluginVitest.configs.recommended,
    files: ['src/**/__tests__/*'],
  },

  ...(vueI18n.configs.recommended as Linter.Config[]),
  {
    settings: {
      'vue-i18n': {
        localeDir: './src/i18n/locales/*.json',
        messageSyntaxVersion: '^11.4.16',
      },
    },
    rules: {
      '@intlify/vue-i18n/no-raw-text': [
        'warn',
        {
          ignorePattern: '^(\\P{L}|ID)+$',
        },
      ],
      '@intlify/vue-i18n/no-unused-keys': [
        'warn',
        {
          extensions: ['.js', '.ts', '.vue'],
        },
      ],
      '@intlify/vue-i18n/no-missing-keys-in-other-locales': 'error',
      '@intlify/vue-i18n/no-missing-keys': 'error',
    },
  },

  {
    name: 'app/custom-rules',
    rules: {
      '@typescript-eslint/no-unused-vars': 'warn',
      '@typescript-eslint/no-explicit-any': 'warn',
      'vue/no-unused-components': 'warn',
      'vue/no-unused-vars': 'warn',
      'no-console': 'warn',
      'no-debugger': 'warn',
    },
  },

  ...pluginOxlint.buildFromOxlintConfigFile('.oxlintrc.json'),

  skipFormatting,
)
