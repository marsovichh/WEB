<script setup>
import { computed, onMounted, ref } from 'vue'
import { apiGet, apiPost } from '../services/api.js'

const loading = ref(true)
const savingPassword = ref(false)
const error = ref('')
const success = ref('')
const data = ref(null)
const showPasswordForm = ref(false)
const passwordForm = ref({ currentPassword: '', newPassword: '', confirmPassword: '' })

const profile = computed(() => data.value?.profile || null)
const stats = computed(() => profile.value?.statistics || {})
const initials = computed(() => {
  const parts = (profile.value?.fullName || 'И').trim().split(/\s+/).filter(Boolean)
  return parts.slice(0, 2).map(part => part[0]?.toLocaleUpperCase('ru-RU')).join('') || 'И'
})
const completionRate = computed(() => {
  const total = Number(stats.value.totalTickets || 0)
  const completed = Number(stats.value.completedTickets || 0)
  return total > 0 ? Math.min(100, Math.round(completed / total * 100)) : 0
})

function formatDate(value) {
  if (!value) return '—'
  return new Intl.DateTimeFormat('ru-RU', { day: '2-digit', month: 'long', year: 'numeric' }).format(new Date(value))
}
function formatDateTime(value) {
  if (!value) return '—'
  return new Intl.DateTimeFormat('ru-RU', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' }).format(new Date(value))
}
function formatDuration(minutes) {
  if (minutes === null || minutes === undefined || !Number.isFinite(Number(minutes))) return 'Недостаточно данных'
  const total = Math.max(0, Math.round(Number(minutes)))
  const hours = Math.floor(total / 60)
  const mins = total % 60
  if (hours && mins) return `${hours} ч ${mins} мин`
  if (hours) return `${hours} ч`
  return `${mins} мин`
}
function statusLabel(status) {
  return ({ New: 'Новая', InProgress: 'В работе', Closed: 'Выполнена', Cancelled: 'Отменена' })[status] || status || '—'
}
function statusClass(status) {
  return ({ New: 'status-new', InProgress: 'status-progress', Closed: 'status-closed', Cancelled: 'status-cancelled' })[status] || ''
}

async function loadProfile() {
  loading.value = true
  error.value = ''
  try {
    data.value = await apiGet('/profile/me')
  } catch (e) {
    error.value = e.message || 'Не удалось загрузить личный кабинет.'
  } finally {
    loading.value = false
  }
}

function openPasswordForm() {
  success.value = ''
  error.value = ''
  passwordForm.value = { currentPassword: '', newPassword: '', confirmPassword: '' }
  showPasswordForm.value = true
}

async function changePassword() {
  error.value = ''
  success.value = ''
  if (passwordForm.value.newPassword.length < 8) {
    error.value = 'Новый пароль должен содержать не менее 8 символов.'
    return
  }
  if (passwordForm.value.newPassword !== passwordForm.value.confirmPassword) {
    error.value = 'Подтверждение нового пароля не совпадает.'
    return
  }

  savingPassword.value = true
  try {
    const result = await apiPost('/profile/change-password', {
      currentPassword: passwordForm.value.currentPassword,
      newPassword: passwordForm.value.newPassword
    })
    success.value = result?.message || 'Пароль изменён.'
    showPasswordForm.value = false
    passwordForm.value = { currentPassword: '', newPassword: '', confirmPassword: '' }
  } catch (e) {
    error.value = e.message || 'Не удалось изменить пароль.'
  } finally {
    savingPassword.value = false
  }
}

onMounted(loadProfile)
</script>

<template>
  <main class="page stack profile-page">
    <header class="page-title">
      <div>
        <h1>Личный кабинет</h1>
        <p>Ваш профиль, рабочая нагрузка и история выполненных заявок</p>
      </div>
      <button class="secondary" :disabled="loading" @click="loadProfile">Обновить данные</button>
    </header>

    <p v-if="error && !data" class="alert error">{{ error }}</p>
    <p v-else-if="error" class="alert error">{{ error }}</p>
    <p v-if="success" class="alert success">{{ success }}</p>

    <div v-if="loading && !data" class="panel profile-loading">Загружаем данные личного кабинета…</div>

    <template v-else-if="profile">
      <section class="profile-hero panel">
        <div class="profile-identity">
          <div class="profile-avatar">{{ initials }}</div>
          <div class="profile-main-data">
            <div class="profile-name-row">
              <h2>{{ profile.fullName }}</h2>
              <span class="profile-badge"><span class="online-dot"></span> Учётная запись активна</span>
            </div>
            <p class="profile-role">Инженер по техническому обслуживанию банкоматной сети</p>
            <div class="profile-meta">
              <span><strong>Табельный номер</strong> #{{ profile.id }}</span>
              <span><strong>Логин</strong> {{ profile.login }}</span>
              <span><strong>В системе с</strong> {{ formatDate(profile.createdAt) }}</span>
            </div>
          </div>
        </div>
        <button class="secondary password-open" @click="openPasswordForm">Изменить пароль</button>
      </section>

      <section class="profile-section">
        <div class="section-heading">
          <div><h2>Показатели работы</h2><p>Сводная статистика по назначенным и выполненным вами заявкам</p></div>
          <span class="period-chip">За всё время</span>
        </div>
        <div class="profile-stats-grid">
          <article class="profile-stat-card">
            <span>Всего заявок</span><strong>{{ stats.totalTickets ?? 0 }}</strong><small>Зафиксировано в системе</small>
          </article>
          <article class="profile-stat-card green">
            <span>Выполнено</span><strong>{{ stats.completedTickets ?? 0 }}</strong><small>Закрытые вами заявки</small>
          </article>
          <article class="profile-stat-card blue">
            <span>В работе</span><strong>{{ stats.activeTickets ?? 0 }}</strong><small>Текущая нагрузка</small>
          </article>
          <article class="profile-stat-card amber">
            <span>Новые</span><strong>{{ stats.newTickets ?? 0 }}</strong><small>Ожидают начала работ</small>
          </article>
          <article class="profile-stat-card red">
            <span>Просрочено</span><strong>{{ stats.overdueTickets ?? 0 }}</strong><small>Активные заявки с истёкшим сроком</small>
          </article>
          <article class="profile-stat-card violet">
            <span>Выполнено в этом месяце</span><strong>{{ stats.completedThisMonth ?? 0 }}</strong><small>С начала текущего месяца</small>
          </article>
        </div>
      </section>

      <section class="profile-performance-grid">
        <article class="panel performance-card">
          <div class="section-heading compact"><div><h2>Эффективность выполнения</h2><p>Сроки и продолжительность работ</p></div></div>
          <div class="performance-main">
            <div class="performance-ring" :style="{ '--progress': `${Number(stats.onTimeCompletionPercent || 0)}%` }">
              <div><strong>{{ Math.round(Number(stats.onTimeCompletionPercent || 0)) }}%</strong><span>В срок</span></div>
            </div>
            <div class="performance-copy">
              <strong>Соблюдение сроков</strong>
              <p>Доля закрытых заявок, выполненных не позднее установленного срока</p>
            </div>
          </div>
          <div class="performance-bottom">
            <div><span>Среднее время выполнения</span><strong>{{ formatDuration(stats.averageCompletionMinutes) }}</strong></div>
            <div><span>Отменено</span><strong>{{ stats.cancelledTickets ?? 0 }}</strong></div>
          </div>
        </article>
        <article class="panel workload-card">
          <div class="section-heading compact"><div><h2>Текущая нагрузка</h2><p>Распределение активных заявок</p></div></div>
          <div class="workload-row"><span>Новые</span><strong>{{ stats.newTickets ?? 0 }}</strong></div>
          <div class="workload-track"><span class="new-fill" :style="{ width: `${stats.activeTickets ? stats.newTickets / stats.activeTickets * 100 : 0}%` }"></span></div>
          <div class="workload-row"><span>В работе</span><strong>{{ stats.inProgressTickets ?? 0 }}</strong></div>
          <div class="workload-track"><span class="progress-fill" :style="{ width: `${stats.activeTickets ? stats.inProgressTickets / stats.activeTickets * 100 : 0}%` }"></span></div>
          <div class="workload-footer"><span>Всего активных заявок</span><strong>{{ stats.activeTickets ?? 0 }}</strong></div>
        </article>
      </section>

      <section class="panel recent-work-panel">
        <div class="section-heading">
          <div><h2>Последние работы</h2><p>Последние 10 заявок, связанных с вашей учётной записью</p></div>
          <RouterLink class="profile-link" to="/requests">Перейти к заявкам →</RouterLink>
        </div>
        <div v-if="!data.recentTickets?.length" class="empty">Пока нет заявок в истории. Назначенные вам работы появятся здесь.</div>
        <div v-else class="table-scroll">
          <table class="profile-table">
            <thead><tr><th>Заявка</th><th>Банкомат</th><th>Неисправность</th><th>Создана</th><th>Срок</th><th>Статус</th><th>Завершена</th></tr></thead>
            <tbody>
              <tr v-for="ticket in data.recentTickets" :key="ticket.id">
                <td><strong>{{ ticket.number }}</strong><small>{{ ticket.title }}</small></td>
                <td><strong>{{ ticket.atmNumber }}</strong><small>{{ ticket.atmAddress }}</small></td>
                <td>{{ ticket.faultType }}<small>{{ ticket.repairMinutes }} мин норматив</small></td>
                <td>{{ formatDateTime(ticket.createdAt) }}</td>
                <td>{{ formatDateTime(ticket.dueDate) }}</td>
                <td><span class="ticket-status" :class="statusClass(ticket.status)">{{ statusLabel(ticket.status) }}</span></td>
                <td>{{ formatDateTime(ticket.completedAt) }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </section>
    </template>

    <div v-if="showPasswordForm" class="modal-backdrop" @click.self="showPasswordForm = false">
      <section class="panel modal-card password-modal">
        <div class="section-heading"><div><h2>Изменение пароля</h2><p>Укажите текущий пароль и придумайте новый</p></div><button class="secondary small" @click="showPasswordForm = false">Закрыть</button></div>
        <form class="password-form" @submit.prevent="changePassword">
          <label>Текущий пароль<input v-model="passwordForm.currentPassword" type="password" autocomplete="current-password" required /></label>
          <label>Новый пароль<input v-model="passwordForm.newPassword" type="password" minlength="8" autocomplete="new-password" required /><small>Не менее 8 символов</small></label>
          <label>Повторите новый пароль<input v-model="passwordForm.confirmPassword" type="password" minlength="8" autocomplete="new-password" required /></label>
          <p v-if="error" class="alert error">{{ error }}</p>
          <div class="modal-actions"><button type="button" class="secondary" @click="showPasswordForm = false">Отмена</button><button type="submit" class="primary" :disabled="savingPassword">{{ savingPassword ? 'Сохраняем…' : 'Сохранить пароль' }}</button></div>
        </form>
      </section>
    </div>
  </main>
</template>

<style scoped>
.profile-page{gap:1.15rem}.profile-hero{display:flex;align-items:center;justify-content:space-between;gap:1.2rem;flex-wrap:wrap;padding:1.45rem}.profile-identity{display:flex;align-items:center;gap:1.1rem;min-width:0}.profile-avatar{width:82px;height:82px;flex:0 0 82px;border-radius:22px;display:grid;place-items:center;background:linear-gradient(140deg,#1d4ed8,#60a5fa);color:white;font-size:1.8rem;font-weight:800;box-shadow:0 8px 18px #2563eb30}.profile-main-data{min-width:0}.profile-name-row{display:flex;align-items:center;gap:.8rem;flex-wrap:wrap}.profile-name-row h2{margin:0;font-size:1.35rem}.profile-badge{display:inline-flex;align-items:center;gap:.4rem;padding:.28rem .65rem;background:#dcfce7;color:#166534;border-radius:999px;font-size:.75rem;font-weight:700}.online-dot{width:7px;height:7px;border-radius:50%;background:#16a34a}.profile-role{margin:.25rem 0 .75rem;color:var(--muted)}.profile-meta{display:flex;gap:.5rem 1.25rem;flex-wrap:wrap;color:var(--muted);font-size:.82rem}.profile-meta strong{color:var(--text);margin-right:.25rem}.password-open{white-space:nowrap}.profile-section{display:grid;gap:.8rem}.section-heading{display:flex;align-items:center;justify-content:space-between;gap:1rem;flex-wrap:wrap}.section-heading h2{margin:0;font-size:1.1rem}.section-heading p{margin:.2rem 0 0;color:var(--muted);font-size:.85rem}.period-chip{border-radius:999px;padding:.35rem .7rem;background:#eef2ff;color:#3730a3;font-size:.78rem;font-weight:700}.profile-stats-grid{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:.8rem}.profile-stat-card{background:white;border:1px solid var(--border);border-radius:13px;padding:1rem 1.1rem;box-shadow:var(--shadow);display:grid;gap:.16rem;min-width:0}.profile-stat-card span{font-size:.82rem;color:var(--muted);font-weight:600}.profile-stat-card strong{font-size:1.9rem;line-height:1.25;color:#1e293b}.profile-stat-card small{color:var(--muted);font-size:.75rem}.profile-stat-card.green strong{color:#15803d}.profile-stat-card.blue strong{color:#1d4ed8}.profile-stat-card.amber strong{color:#b45309}.profile-stat-card.red strong{color:#b91c1c}.profile-stat-card.violet strong{color:#6d28d9}.profile-performance-grid{display:grid;grid-template-columns:1.1fr .9fr;gap:.9rem}.performance-card,.workload-card{min-width:0}.section-heading.compact{margin-bottom:1.1rem}.performance-main{display:flex;align-items:center;gap:1.2rem;padding:.5rem 0 1.1rem}.performance-ring{width:116px;height:116px;flex:0 0 116px;border-radius:50%;display:grid;place-items:center;background:conic-gradient(#16a34a var(--progress),#e2e8f0 0);position:relative}.performance-ring:before{content:'';position:absolute;inset:9px;background:white;border-radius:50%}.performance-ring>div{position:relative;display:grid;text-align:center}.performance-ring strong{font-size:1.55rem;line-height:1.2}.performance-ring span{font-size:.72rem;color:var(--muted)}.performance-copy strong{font-size:1rem}.performance-copy p{color:var(--muted);font-size:.83rem;margin:.25rem 0 0;max-width:330px}.performance-bottom{border-top:1px solid var(--border);padding-top:.9rem;display:grid;grid-template-columns:1fr 1fr;gap:1rem}.performance-bottom div{display:grid;gap:.18rem}.performance-bottom span{font-size:.77rem;color:var(--muted)}.performance-bottom strong{font-size:1.05rem}.workload-row{display:flex;justify-content:space-between;align-items:center;font-size:.85rem;margin:.6rem 0 .35rem}.workload-row span{color:var(--muted)}.workload-track{height:9px;border-radius:99px;background:#eef2f7;overflow:hidden}.workload-track span{display:block;height:100%;border-radius:99px;min-width:0}.new-fill{background:#3b82f6}.progress-fill{background:#d97706}.workload-footer{margin-top:1.1rem;padding-top:.85rem;border-top:1px solid var(--border);display:flex;justify-content:space-between;align-items:center}.workload-footer span{color:var(--muted);font-size:.82rem}.workload-footer strong{font-size:1.25rem}.recent-work-panel{min-width:0}.profile-link{font-size:.85rem;color:#1d4ed8;text-decoration:none;font-weight:700}.profile-table{min-width:1000px}.profile-table td small{display:block;max-width:220px;color:var(--muted);font-size:.74rem;white-space:normal;margin-top:.15rem}.ticket-status{display:inline-block;padding:.25rem .55rem;border-radius:99px;font-size:.75rem;font-weight:700;white-space:nowrap}.status-new{background:#dbeafe;color:#1e40af}.status-progress{background:#fef3c7;color:#92400e}.status-closed{background:#dcfce7;color:#166534}.status-cancelled{background:#fee2e2;color:#991b1b}.profile-loading{padding:2rem;color:var(--muted);text-align:center}.password-modal{width:min(520px,100%)}.password-form{display:grid;gap:.85rem}.password-form label{display:grid;gap:.35rem;font-weight:600;font-size:.88rem}.password-form label small{font-weight:400;color:var(--muted)}.empty{padding:2.2rem;text-align:center;color:var(--muted)}
@media(max-width:900px){.profile-performance-grid{grid-template-columns:1fr}.profile-stats-grid{grid-template-columns:repeat(2,minmax(0,1fr))}}
@media(max-width:560px){.profile-hero{align-items:flex-start}.profile-avatar{width:64px;height:64px;flex-basis:64px;border-radius:18px;font-size:1.4rem}.profile-name-row h2{font-size:1.15rem}.profile-meta{display:grid;gap:.35rem}.profile-stats-grid{grid-template-columns:1fr 1fr}.profile-stat-card{padding:.8rem}.profile-stat-card strong{font-size:1.55rem}.performance-main{gap:.8rem}.performance-ring{width:92px;height:92px;flex-basis:92px}.performance-ring strong{font-size:1.25rem}}
</style>
