# Frontend (Vue 3 SPA / PWA)

Webový frontend e-learningu. Mluví s ASP.NET Core API přes `/api`.

## Tech stack

| Vrstva       | Technologie                               |
|--------------|-------------------------------------------|
| Framework    | Vue 3 + `<script setup>` + TypeScript     |
| Build        | Vite (`@/` → `src/`)                      |
| Routing      | Vue Router (lazy routes)                  |
| Server state | TanStack Vue Query                        |
| Client state | Pinia (prakticky jen auth)                |
| UI           | OpenVue (fork PrimeVue) + Tailwind CSS v4 |
| HTTP         | Axios (+ `jwt-decode`)                    |
| Formuláře    | VeeValidate                               |
| i18n         | Vue I18n (`cs`, `en`)                     |
| Utilities    | VueUse                                    |
| Testy        | Vitest (unit), Playwright (e2e)           |

Node: `^22.18` nebo `>=24.12`. Aplikace je PWA (`vite-plugin-pwa` + manifest v `vite.config.ts`).

## Struktura

```text
src/
├── assets/           # styly (Tailwind)
├── components/       # UI podle domény (courses, instructor, admin, …)
├── composables/      # Vue Query hooky + usePermissions
├── i18n/             # locale JSON (cs, en)
├── layouts/          # Auth / Main / Instructor / Admin
├── router/           # routes.ts + beforeEach guard
├── services/         # čisté API volání (axios)
├── stores/           # Pinia (auth)
├── types/            # DTO a route meta
├── utils/            # formátování, sanitizace HTML, parse ID
├── views/            # stránky napojené na router
├── App.vue
├── main.ts
├── auto-imports.d.ts # generované – neupravovat ručně
└── components.d.ts   # generované – neupravovat ručně
```

## Spuštění

```bash
cd frontend
cp .env.example .env   # VITE_API_URL=/api
npm install
npm run dev            # http://localhost:5173
```

Vite proxy směruje `/api` na backend (`http://localhost:8080`, případně `VITE_DEV_API_PROXY`). Backend spusť z IDE +
`docker compose -f docker-compose.dev.backend.yaml up -d`, nebo celý stack přes `docker-compose.dev.frontend.yaml`.

## Tok dat

1. View / komponenta zavolá composable (`useCourseDetailQuery`, `useEnrollCourseMutation`, …).
2. Composable použije TanStack Query a klíč z `composables/queryKeys.ts`.
3. `queryFn` / `mutationFn` volá **service** (`coursesService.getById`, …).
4. Service jde přes sdílenou axios instanci `api` v `services/api.ts`.

Services nic necachují a neznají Vue. Query řeší loading, cache a invalidaci.

**Pravidlo:** data z API → Vue Query. Pinia jen pro klientský stav (access token, user z JWT).

Po mutaci obvykle invalidujeme příslušnou větev `queryKeys` (např. `queryKeys.courses.all`). Výchozí QueryClient
(`main.ts`): `staleTime` 5 minut, `retry: 1`, bez refetch při focusu okna.

## API klient

Axios (`services/api.ts`):

- `withCredentials: true` (HttpOnly refresh cookie)
- request interceptor: `Authorization: Bearer …`, `Accept-Language` podle locale
- response interceptor: při `401` tichý refresh + fronta paralelních requestů; když refresh spadne → clear session a
  redirect na login

Chyby (ProblemDetails): `getApiErrorMessage()`. Stránkování/filtry: `serializeQueryParams()` – objekt `Filters` se
serializuje na JSON string. Typy DTO: `types/api.ts` (wrapper `data` + `metadata`).

## Autentizace

Access token je **jen v paměti** (Pinia). Refresh token je HttpOnly cookie ze serveru.

Po obnovení stránky:

1. Router guard počká na `authStore.initializeAuth()`.
2. Pokud je v `localStorage` flag `has_session`, zavolá se `POST /api/auth/refresh`.
3. Bez flagu / při neúspěchu zůstane uživatel odhlášený.

Login/register nastaví token + user + `has_session`. Logout volá API a smaže lokální stav.

Role: `Admin` | `Instructor` | `Student` (`UserRoles` v `types/api.ts`).

## Routing a RBAC

Routy: `router/routes.ts`. Meta:

- `requiresAuth` – musí být přihlášený
- `guestOnly` – login/register; přihlášený → home
- `roles` – seznam povolených rolí; jinak → `/forbidden`

| Cesta                            | Layout           | Kdo               |
|----------------------------------|------------------|-------------------|
| `/login`, `/register`            | AuthLayout       | host              |
| `/`, kurzy, lekce, kvízy, profil | MainLayout       | přihlášený        |
| `/instructor…`                   | InstructorLayout | Instructor, Admin |
| `/admin…`                        | AdminLayout      | Admin             |

V UI stejná logika přes `usePermissions()` (`canManageCourses`, `canManageUsers`, …).

## Domény v UI

- **Student:** katalog/home, detail kurzu, lekce, kvíz, zápis, profil
- **Lektor:** dashboard + editor kurzu (sekce, lekce, kvízy, otázky)
- **Admin:** uživatelé, role, sessions

Komponenty podle domény (`components/courses`, `components/instructor`, …). Views spíš skládají a napojují query; těžší
UI je v components. HTML z Quillu před vykreslením přes `sanitizeHtml` (`utils/html.ts` + DOMPurify).

## i18n a UI

Locale default `cs`, fallback `en`, preference v `localStorage` (`app_locale`). Texty: `i18n/locales/*.json`.

OpenVue téma Aura, dark mode přes třídu `.dark` (VueUse `useDark`). Ikony: `@openvue/openicons` → `oi oi-*` (např.
`<i class="oi oi-home" />`, `icon="oi oi-sun"`).

Vue / VueUse / OpenVue / VeeValidate / composables / services se auto-importují (`vite.config.ts`) – nemusíš psát
`import { ref } from 'vue'` ani `import { Button } from 'openvue'`.

## Konvence

- Nové API → service metoda → query/mutation composable → případně nový `queryKeys` záznam
- Parametry query berou `MaybeRefOrGetter` (`ref` i plain hodnoty)
- ID z route: `parsePositiveId` (`utils/route.ts`)
- Toast / confirm: `useToast`, `useConfirm`

## Testy a kvalita

```bash
npm run test:unit
npm run type-check
npm run lint
npm run format
```

E2e (Playwright) potřebuje backend na `:8080` s Development seedem (`student`/`student`, `admin`/`admin`) a DB/Redis:

```bash
npx playwright install chromium
npm run test:e2e
# interaktivně: npm run test:e2e:ui  (vypni Watch, jinak HMR restartuje testy dokola)
```

Playwright si sám zvedne Vite; API jde přes same-origin `/api` proxy. Speky: `e2e/` (auth, RBAC, enroll, learning path,
admin, instructor).