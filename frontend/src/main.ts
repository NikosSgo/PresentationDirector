import { createApp } from 'vue'
import { createPinia } from 'pinia'
import { PiniaColada } from '@pinia/colada'
import './style.css'
import App from './App.vue'
import router from '@/router'
import { createSignalRPlugin } from '@/signalr'

const app = createApp(App)
const pinia = createPinia()

app.use(pinia)
app.use(PiniaColada)
app.use(router)
app.use(createSignalRPlugin())
app.mount('#app')
