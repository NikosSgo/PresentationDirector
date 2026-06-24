<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import AppButton from '@/components/ui/AppButton.vue'
import { toast } from 'vue-sonner'

const router = useRouter()
const auth = useAuthStore()
const error = ref<string | null>(null)

onMounted(async () => {
  try {
    const returnUrl = await auth.handleCallback(window.location.href)
    await router.replace(returnUrl)
  } catch (err) {
    error.value = err instanceof Error ? err.message : 'Authentication failed'
    toast.error(error.value)
  }
})
</script>

<template>
  <div class="min-h-screen flex items-center justify-center p-6">
    <div class="text-center">
      <p v-if="error" class="text-danger">{{ error }}</p>
      <p v-else class="text-text-muted">Completing authentication...</p>
      <AppButton v-if="error" variant="primary" class="mt-4" @click="router.push('/login')">
        Try again
      </AppButton>
    </div>
  </div>
</template>
