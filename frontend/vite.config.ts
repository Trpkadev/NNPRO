import { fileURLToPath, URL } from 'node:url'

import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import vueDevTools from 'vite-plugin-vue-devtools'
import tailwindcss from '@tailwindcss/vite'
import AutoImport from 'unplugin-auto-import/vite'
import Components from 'unplugin-vue-components/vite'
import { PrimeVueResolver } from '@openvue/auto-import-resolver'
import { VitePWA } from 'vite-plugin-pwa'

const isPlaywright = process.env.PLAYWRIGHT === '1'

// https://vite.dev/config/
export default defineConfig({
  plugins: [
    vue(),
    !isPlaywright && vueDevTools(),
    tailwindcss(),
    AutoImport({
      // Automatické importy funkcí a composables
      imports: [
        'vue',
        'vue-router',
        'pinia',
        '@vueuse/core',
        'vue-i18n',
        'vee-validate',
        {
          '@tanstack/vue-query': ['useQuery', 'useMutation', 'useQueryClient', 'useInfiniteQuery'],
          'jwt-decode': ['jwtDecode'],
          'openvue/useconfirm': ['useConfirm'],
          'openvue/usetoast': ['useToast'],
        },
      ],
      dts: isPlaywright ? false : 'src/auto-imports.d.ts',
      dirs: [
        'src/composables/**',
        'src/stores/**',
        'src/services/**',
        'src/i18n/**',
        'src/types/**',
        'src/utils/**',
        'src/router/**',
      ],
      vueTemplate: true,
      eslintrc: {
        enabled: !isPlaywright,
        filepath: './.eslintrc-auto-import.json',
        globalsPropValue: true,
      },
    }),
    Components({
      // Automatické importy vlastních komponent + OpenVue komponent
      dts: isPlaywright ? false : 'src/components.d.ts',
      resolvers: [PrimeVueResolver()],
    }),
    !isPlaywright &&
      VitePWA({
        registerType: 'autoUpdate',
        includeAssets: ['favicon.ico', 'apple-touch-icon.png'],
        manifest: {
          name: 'E-Learning Platforma',
          short_name: 'E-Learning',
          description: 'Vzdělávací systém s kurzy a interaktivními kvízy',
          theme_color: '#10b981',
          background_color: '#ffffff',
          display: 'standalone',
          icons: [
            {
              src: '/pwa-192x192.png',
              sizes: '192x192',
              type: 'image/png',
            },
            {
              src: '/pwa-512x512.png',
              sizes: '512x512',
              type: 'image/png',
              purpose: 'any',
            },
            {
              src: '/pwa-512x512.png',
              sizes: '512x512',
              type: 'image/png',
              purpose: 'maskable',
            },
          ],
          screenshots: [
            {
              src: '/screenshot-desktop.png',
              sizes: '1319x855',
              type: 'image/png',
              form_factor: 'wide',
              label: 'Přehled kurzů na desktopu',
            },
            {
              src: '/screenshot-mobile.png',
              sizes: '417x822',
              type: 'image/png',
              form_factor: 'narrow',
              label: 'Přehled kurzů na mobilu',
            },
          ],
        },
        workbox: {
          globPatterns: ['**/*.{js,css,html,ico,png,svg,woff2}'],
        },
      }),
  ].filter(Boolean),
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    proxy: {
      '/api': {
        target: process.env.VITE_DEV_API_PROXY ?? 'http://localhost:8080',
        changeOrigin: true,
      },
    },
  },
})
