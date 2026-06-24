<script setup lang="ts">
import { watch, onMounted } from 'vue'
import { RouterView } from 'vue-router'
import { Toaster } from 'vue-sonner'
import 'vue-sonner/style.css'
import { useAuthStore } from '@/stores/auth'
import { injectSignalR } from '@/signalr'
import { useTheme } from '@/composables/useTheme'

// Activate theme management (applies & persists data-theme on <html>)
const { isDark } = useTheme()

const signalR = injectSignalR()
const auth = useAuthStore()

// Keep the SignalR WebSocket alive for the entire authenticated session.
// Connection is established on login / app start (if session restored from storage)
// and torn down on logout.
watch(() => auth.isAuthenticated, (authed) => {
  if (authed) {
    signalR.connect()
  } else {
    signalR.disconnect()
  }
}, { immediate: true })
</script>

<template>
  <RouterView />
  <Toaster richColors closeButton :theme="isDark ? 'dark' : 'light'" position="top-right" />
</template>
