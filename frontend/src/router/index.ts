import { createRouter, createWebHistory } from 'vue-router'
import { useAuthStore } from '@/stores/auth'

const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes: [
    { path: '/', redirect: '/director' },
    {
      path: '/login',
      name: 'login',
      component: () => import('@/pages/auth/LoginPage.vue'),
    },
    {
      path: '/login/callback',
      name: 'auth-callback',
      component: () => import('@/pages/auth/AuthCallbackPage.vue'),
    },
    { path: '/director', redirect: '/director/projects' },
    {
      path: '/director/projects',
      name: 'director-hub',
      component: () => import('@/pages/director/DirectorHubPage.vue'),
      meta: { requiresAuth: true },
    },
    {
      path: '/director/:projectId',
      name: 'director-editor',
      component: () => import('@/pages/director/DirectorEditorPage.vue'),
      meta: { requiresAuth: true },
    },
    // Dev-only component sandbox (isolated primitive gallery, no auth/backend)
    ...(import.meta.env.DEV
      ? [{
          path: '/sandbox',
          name: 'sandbox',
          component: () => import('@/pages/dev/SandboxPage.vue'),
        }]
      : []),
  ],
})

router.beforeEach((to) => {
  if (to.meta.requiresAuth) {
    const auth = useAuthStore()
    if (!auth.isAuthenticated) {
      return { name: 'login', query: { returnUrl: to.fullPath } }
    }
  }
})

export default router

