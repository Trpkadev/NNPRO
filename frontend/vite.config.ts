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
        // Všechny ikony a statické assety už zachytí workbox.globPatterns (bez duplicitního precachování)
        includeAssets: [],
        includeManifestIcons: false,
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
              sizes: '1320x851',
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
          // Vynechá zastaralý 592 kB SVG icon font a náhledové screenshoty pro rychlejší a spolehlivější instalaci SW
          globPatterns: ['**/*.{js,css,html,ico,png,woff2}'],
          globIgnores: ['**/screenshot-*.png'],
          maximumFileSizeToCacheInBytes: 4 * 1024 * 1024,
          cleanupOutdatedCaches: true,
          clientsClaim: true,
          skipWaiting: true,
          navigateFallbackDenylist: [/^\/api\//],
          runtimeCaching: [
            {
              // Studijní obsah (kurzy, sekce, lekce, kvízy, vlastní postup) – online vždy čerstvé, offline z cache
              urlPattern: ({ url, request }) =>
                request.method === 'GET' &&
                /^\/api\/(?:courses|sections|lessons|quizzes|users\/me)(?:\/|$)/i.test(
                  url.pathname,
                ),
              handler: 'NetworkFirst',
              options: {
                cacheName: 'api-content-cache',
                networkTimeoutSeconds: 5,
                cacheableResponse: {
                  statuses: [0, 200],
                },
                expiration: {
                  maxEntries: 150,
                  maxAgeSeconds: 60 * 60 * 24 * 7,
                },
              },
            },
            {
              // Nahrané obrázky a přílohy (immutable podle ID, bez 206 range video streamů)
              urlPattern: ({ url, request }) =>
                request.method === 'GET' &&
                /^\/api\/files\/\d+(?:\/download)?$/i.test(url.pathname),
              handler: 'CacheFirst',
              options: {
                cacheName: 'api-files-cache',
                cacheableResponse: {
                  statuses: [200],
                },
                expiration: {
                  maxEntries: 60,
                  maxAgeSeconds: 60 * 60 * 24 * 7,
                },
              },
            },
          ],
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
