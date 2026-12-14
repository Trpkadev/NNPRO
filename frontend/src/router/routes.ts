import type { RouteRecordRaw } from 'vue-router'
import { UserRoles } from '@/types/api'
import '@/types/auth'

// Základní layouty a studentské pohledy importujeme staticky,
// aby fungovaly spolehlivě i offline bez závislosti na stažení lazy chunků.
import AuthLayout from '@/layouts/AuthLayout.vue'
import MainLayout from '@/layouts/MainLayout.vue'
import LoginView from '@/views/auth/LoginView.vue'
import RegisterView from '@/views/auth/RegisterView.vue'
import HomeView from '@/views/HomeView.vue'
import ProfileView from '@/views/ProfileView.vue'
import CourseDetailView from '@/views/courses/CourseDetailView.vue'
import LessonDetailView from '@/views/courses/LessonDetailView.vue'
import ForbiddenView from '@/views/ForbiddenView.vue'
import NotFoundView from '@/views/NotFoundView.vue'

export const routes: RouteRecordRaw[] = [
  // Autentizační routy (AuthLayout)
  {
    path: '/auth',
    component: AuthLayout,
    meta: { requiresAuth: false, guestOnly: true, layout: 'auth' },
    children: [
      {
        path: '/login',
        name: 'login',
        component: LoginView,
        meta: { requiresAuth: false, guestOnly: true, layout: 'auth' },
      },
      {
        path: '/register',
        name: 'register',
        component: RegisterView,
        meta: { requiresAuth: false, guestOnly: true, layout: 'auth' },
      },
    ],
  },

  // Hlavní aplikační routy (MainLayout)
  {
    path: '/',
    component: MainLayout,
    meta: { requiresAuth: true, layout: 'main' },
    children: [
      {
        path: '',
        name: 'home',
        component: HomeView,
        meta: { requiresAuth: true, layout: 'main' },
      },
      {
        path: 'profile',
        name: 'profile',
        component: ProfileView,
        meta: { requiresAuth: true, layout: 'main' },
      },
      {
        path: 'courses/:id',
        name: 'course-detail',
        component: CourseDetailView,
        meta: { requiresAuth: true, layout: 'main' },
      },
      {
        path: 'courses/:courseId/lessons/:lessonId',
        name: 'lesson-detail',
        component: LessonDetailView,
        meta: { requiresAuth: true, layout: 'main' },
      },
      {
        path: 'courses/:courseId/quizzes/:quizId',
        name: 'quiz-detail',
        component: () => import('@/views/courses/QuizDetailView.vue'),
        meta: { requiresAuth: true, layout: 'main' },
      },

      // Lektorská sekce (RBAC: Instructor, Admin) – lazy kvůli Quillu a tabulkám
      {
        path: 'instructor',
        component: () => import('@/layouts/InstructorLayout.vue'),
        meta: {
          requiresAuth: true,
          roles: [UserRoles.Instructor, UserRoles.Admin],
          layout: 'instructor',
        },
        children: [
          {
            path: '',
            name: 'instructor-dashboard',
            component: () => import('@/views/instructor/InstructorDashboardView.vue'),
            meta: {
              requiresAuth: true,
              roles: [UserRoles.Instructor, UserRoles.Admin],
              layout: 'instructor',
            },
          },
          {
            path: 'courses/:id',
            name: 'instructor-course-editor',
            component: () => import('@/views/instructor/InstructorCourseEditorView.vue'),
            meta: {
              requiresAuth: true,
              roles: [UserRoles.Instructor, UserRoles.Admin],
              layout: 'instructor',
            },
          },
        ],
      },

      // Administrační sekce (RBAC: Admin) – lazy kvůli DataTable
      {
        path: 'admin',
        component: () => import('@/layouts/AdminLayout.vue'),
        meta: {
          requiresAuth: true,
          roles: [UserRoles.Admin],
          layout: 'admin',
        },
        children: [
          {
            path: '',
            name: 'admin-dashboard',
            component: () => import('@/views/admin/AdminDashboardView.vue'),
            meta: {
              requiresAuth: true,
              roles: [UserRoles.Admin],
              layout: 'admin',
            },
          },
        ],
      },

      // 403 Přístup odepřen
      {
        path: 'forbidden',
        name: 'forbidden',
        component: ForbiddenView,
        meta: { requiresAuth: false, layout: 'main' },
      },
    ],
  },

  // Záchytná routa pro 404 (Not Found)
  {
    path: '/:pathMatch(.*)*',
    name: 'not-found',
    component: NotFoundView,
    meta: { requiresAuth: false, layout: 'empty' },
  },
]
