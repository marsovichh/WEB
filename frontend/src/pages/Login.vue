<script setup>
import { ref } from 'vue'
import { useRouter, useRoute } from 'vue-router'
import { apiFetch, readApiResponse } from '../services/api.js'
const router = useRouter(); const route = useRoute()
const form = ref({ login: '', password: '' }); const loading = ref(false); const error = ref('')
async function submit() {
  error.value = ''; loading.value = true
  try {
    const result = await readApiResponse(await apiFetch('/auth/login', { method: 'POST', body: JSON.stringify(form.value) }))
    localStorage.setItem('authToken', result.token); localStorage.setItem('authUser', JSON.stringify(result.user))
    await router.replace(route.query.redirect || (result.user.role === 'Admin' ? '/atms' : '/'))
  } catch (e) { error.value = e.message || 'Не удалось выполнить вход' }
  finally { loading.value = false }
}
</script>
<template>
  <main class="page login-page"><section class="login-card"><div class="login-icon">🏧</div><h1>Вход в систему</h1><p class="muted">Управление техническим обслуживанием банкоматной сети</p>
    <form @submit.prevent="submit"><label>Логин<input v-model.trim="form.login" autocomplete="username" required autofocus /></label><label>Пароль<input v-model="form.password" type="password" autocomplete="current-password" required /></label><p v-if="error" class="error">{{ error }}</p><button class="primary full" :disabled="loading">{{ loading ? 'Выполняется вход…' : 'Войти' }}</button></form>
  </section></main>
</template>
<style scoped>
.login-page{min-height:70vh;display:grid;place-items:center}.login-card{width:min(100%,430px);background:white;padding:2rem;border:1px solid var(--border);border-radius:18px;box-shadow:var(--shadow)}.login-icon{text-align:center;font-size:2.5rem}.login-card h1{text-align:center;margin:.5rem 0}.muted{text-align:center;color:var(--muted);margin:0 0 1.5rem}.login-card form{display:grid;gap:1rem}.login-card label{display:grid;gap:.4rem;font-weight:600}.error{color:#b91c1c;margin:0}.full{width:100%}
</style>
