<script setup lang="ts">
import { onMounted } from 'vue'
import { useRouter, useRoute } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import AppButton from '@/components/ui/AppButton.vue'
import { toast } from 'vue-sonner'

const router = useRouter()
const route = useRoute()
const auth = useAuthStore()

onMounted(() => {
  if (auth.isAuthenticated) {
    const returnUrl = (route.query.returnUrl as string) || '/director/projects'
    router.replace(returnUrl)
  }
  if (auth.error) {
    toast.error(auth.error)
  }
})

function handleLogin() {
  const returnUrl = (route.query.returnUrl as string) || '/director/projects'
  auth.startLogin(returnUrl)
}
</script>

<template>
  <div class="app-canvas min-h-screen flex items-center justify-center p-6 relative overflow-hidden">

    <div class="w-full max-w-sm text-center relative">
      <!-- Logo area -->
      <div class="mb-10">
        <div class="w-14 h-14 mx-auto mb-5 rounded-2xl border border-accent/20 bg-accent/[0.06] flex items-center justify-center">
          <svg class="w-7 h-7 text-accent" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round">
            <polygon points="23 7 16 12 23 17 23 7" />
            <rect x="1" y="5" width="15" height="14" rx="2" ry="2" />
          </svg>
        </div>
        <p class="text-[0.65rem] font-bold tracking-[0.2em] uppercase text-accent mb-2">Director Engine</p>
        <h1 class="text-[1.6rem] font-display font-semibold leading-tight text-text-strong">AI Video Editor</h1>
        <p class="text-text-muted text-sm mt-2 max-w-[260px] mx-auto leading-relaxed">
          Sign in to start editing with timeline, renders, and AI-powered assistance.
        </p>
      </div>

      <!-- Login card -->
      <div class="rounded-xl border border-surface-border bg-surface-3 shadow-[var(--shadow-2)]">
        <div class="p-6">
          <p v-if="auth.error" class="text-danger text-xs mb-4 bg-danger/10 border border-danger/20 rounded-lg px-3 py-2">
            {{ auth.error }}
          </p>

          <AppButton
            variant="primary"
            size="lg"
            class="w-full h-12 text-base font-bold"
            :loading="auth.isLoading"
            @click="handleLogin"
          >
            <template #default>
              <span class="flex items-center justify-center gap-2">
                <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                  <rect x="3" y="11" width="18" height="11" rx="2" ry="2" />
                  <path d="M7 11V7a5 5 0 0 1 10 0v4" />
                </svg>
                Continue with Keycloak
              </span>
            </template>
          </AppButton>
        </div>
      </div>

      <p class="text-text-muted/50 text-[0.6rem] mt-6 tracking-wide">
        Director Engine v0.1
      </p>
    </div>
  </div>
</template>
