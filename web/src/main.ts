import { createApp, watch } from 'vue'
import { createPinia } from 'pinia'
import App from './App.vue'
import { buildRouter } from './router'
import { useAuthStore } from './stores/auth'
import './style.css'

const app = createApp(App)
const pinia = createPinia()
app.use(pinia)
const router = buildRouter()
app.use(router)

// When a refresh is rejected the session is over: send the user to the login page.
const auth = useAuthStore(pinia)
watch(
  () => auth.sessionExpired,
  (expired) => {
    if (expired && router.currentRoute.value.meta.requiresAuth) {
      router.push({ name: 'login', query: { redirect: router.currentRoute.value.fullPath } })
    }
  },
)

app.mount('#app')
