<script setup>
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { getCurrentUser, logout } from '../services/api.js'

const route = useRoute()
const user = ref(getCurrentUser())
watch(() => route.fullPath, () => { user.value = getCurrentUser() }, { immediate: true })
const isAdmin = computed(() => user.value?.role === 'Admin')
const isEngineer = computed(() => user.value?.role === 'Engineer')
</script>

<template>
  <header class="app-header">
    <RouterLink to="/" class="brand">
      <span class="brand-mark">🏧</span>
      <span><strong>ATM Service</strong><small>Управление банкоматной сетью</small></span>
    </RouterLink>
    <nav v-if="user" class="nav">
      <RouterLink to="/">Главная</RouterLink>
      <RouterLink to="/requests">Заявки и маршруты</RouterLink>
      <RouterLink v-if="isAdmin" to="/engineers">Инженеры</RouterLink>
      <RouterLink v-if="isEngineer" to="/profile">Мой профиль</RouterLink>
    </nav>
    <div v-if="user" class="user-menu">
      <RouterLink v-if="isEngineer" class="profile-shortcut" to="/profile">{{ user.fullName }} · Инженер</RouterLink>
      <span v-else>{{ user.fullName }} · Администратор</span>
      <button class="secondary small" @click="logout">Выйти</button>
    </div>
  </header>
</template>

<style scoped>
.app-header{display:flex;align-items:center;justify-content:space-between;gap:1rem;flex-wrap:wrap;padding:1rem 1.2rem;background:white;border:1px solid var(--border);border-radius:14px;box-shadow:var(--shadow);margin-bottom:1.25rem}
.brand{display:flex;align-items:center;gap:.7rem;color:var(--text);text-decoration:none}.brand-mark{font-size:1.7rem}.brand strong,.brand small{display:block}.brand small{font-size:.75rem;color:var(--muted)}
.nav{display:flex;gap:.3rem;flex-wrap:wrap}.nav a{padding:.5rem .7rem;border-radius:8px;color:var(--text);text-decoration:none;font-weight:600}.nav a.router-link-active{background:#eaf1ff;color:#1d4ed8}
.user-menu{display:flex;align-items:center;gap:.7rem;font-size:.85rem;color:var(--muted)}.profile-shortcut{color:var(--muted);text-decoration:none}.profile-shortcut:hover{color:#1d4ed8}
@media(max-width:760px){.app-header{align-items:flex-start}.nav{width:100%}.user-menu{width:100%;justify-content:space-between}}
</style>
