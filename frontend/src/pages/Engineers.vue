<script setup>
import { computed, onMounted, ref } from 'vue'
import { apiGet, apiPost, apiPatch, apiDelete } from '../services/api.js'

const users = ref([])
const loading = ref(false)
const saving = ref(false)
const error = ref('')
const message = ref('')
const showInactive = ref(false)
const showCreateForm = ref(false)
const showEdit = ref(false)
const createForm = ref({ login: '', fullName: '', password: '' })
const editForm = ref({ id: null, login: '', fullName: '', password: '' })

const visibleUsers = computed(() => users.value.filter(user => showInactive.value || user.isActive))
const activeUsers = computed(() => users.value.filter(user => user.isActive))
const summary = computed(() => ({
  activeEngineers: activeUsers.value.length,
  activeTickets: activeUsers.value.reduce((sum, user) => sum + Number(user.activeTickets || 0), 0),
  completedTickets: activeUsers.value.reduce((sum, user) => sum + Number(user.completedTickets || 0), 0),
  overdueTickets: activeUsers.value.reduce((sum, user) => sum + Number(user.overdueTickets || 0), 0)
}))

async function load() {
  loading.value = true
  error.value = ''
  try {
    users.value = await apiGet('/users')
  } catch (e) {
    error.value = `Не удалось загрузить инженеров: ${e.message}`
  } finally {
    loading.value = false
  }
}

function openCreateForm() {
  createForm.value = { login: '', fullName: '', password: '' }
  error.value = ''
  message.value = ''
  showCreateForm.value = true
}

function closeCreateForm() {
  if (saving.value) return
  showCreateForm.value = false
}

async function create() {
  error.value = ''
  message.value = ''
  if (createForm.value.password.length < 8) {
    error.value = 'Пароль должен содержать не менее 8 символов.'
    return
  }
  saving.value = true
  try {
    await apiPost('/users/engineers', createForm.value)
    message.value = `Учётная запись инженера ${createForm.value.fullName.trim()} создана.`
    createForm.value = { login: '', fullName: '', password: '' }
    showCreateForm.value = false
    await load()
  } catch (e) {
    error.value = e.message
  } finally {
    saving.value = false
  }
}

function openEdit(user) {
  editForm.value = {
    id: user.id,
    login: user.login || '',
    fullName: user.fullName || '',
    password: ''
  }
  error.value = ''
  showEdit.value = true
}

async function saveEdit() {
  error.value = ''
  message.value = ''
  if (!editForm.value.login.trim() || !editForm.value.fullName.trim()) {
    error.value = 'Заполните ФИО и логин.'
    return
  }
  if (editForm.value.password && editForm.value.password.length < 8) {
    error.value = 'Новый пароль должен содержать не менее 8 символов.'
    return
  }

  saving.value = true
  try {
    await apiPatch(`/users/${editForm.value.id}`, {
      login: editForm.value.login.trim(),
      fullName: editForm.value.fullName.trim(),
      password: editForm.value.password || null
    })
    message.value = 'Данные инженера обновлены.'
    showEdit.value = false
    await load()
  } catch (e) {
    error.value = e.message
  } finally {
    saving.value = false
  }
}

async function deactivate(user) {
  if (Number(user.activeTickets || 0) > 0) {
    error.value = `Нельзя удалить ${user.fullName}: сначала переназначьте ${user.activeTickets} активных заявок.`
    return
  }
  if (!window.confirm(`Удалить учётную запись инженера «${user.fullName}»? История заявок и статистика сохранятся.`)) return
  error.value = ''
  message.value = ''
  try {
    await apiDelete(`/users/${user.id}`)
    message.value = `Учётная запись ${user.fullName} деактивирована. История работ сохранена.`
    await load()
  } catch (e) {
    error.value = e.message
  }
}

async function restore(user) {
  error.value = ''
  message.value = ''
  try {
    await apiPatch(`/users/${user.id}/restore`, {})
    message.value = `Учётная запись ${user.fullName} восстановлена.`
    await load()
  } catch (e) {
    error.value = e.message
  }
}

function formatDuration(minutes) {
  if (minutes === null || minutes === undefined || !Number.isFinite(Number(minutes))) return '—'
  const rounded = Math.round(Number(minutes))
  if (rounded < 60) return `${rounded} мин.`
  const hours = Math.floor(rounded / 60)
  const rest = rounded % 60
  return rest ? `${hours} ч ${rest} мин.` : `${hours} ч`
}

function completionRate(user) {
  const total = Number(user.totalTickets || 0)
  return total ? Math.round(Number(user.completedTickets || 0) / total * 100) : 0
}

onMounted(load)
</script>

<template>
  <main class="page stack engineers-page">
    <header class="page-title">
      <div>
        <h1>Инженеры</h1>
        <p>Регистрация специалистов, управление учётными записями и статистика выполнения заявок</p>
      </div>
      <button class="secondary" :disabled="loading" @click="load">Обновить</button>
    </header>

    <p v-if="error" class="alert error">{{ error }}</p>
    <p v-if="message" class="alert success">{{ message }}</p>

    <section class="engineer-stats">
      <article class="panel stat-card"><span>Активные инженеры</span><strong>{{ summary.activeEngineers }}</strong><small>Действующие учётные записи</small></article>
      <article class="panel stat-card"><span>Активные заявки</span><strong>{{ summary.activeTickets }}</strong><small>Новые и в работе</small></article>
      <article class="panel stat-card"><span>Выполнено заявок</span><strong class="green-value">{{ summary.completedTickets }}</strong><small>По действующим инженерам</small></article>
      <article class="panel stat-card"><span>Просроченные заявки</span><strong class="red-value">{{ summary.overdueTickets }}</strong><small>Требуют внимания</small></article>
    </section>

    <section class="panel">
      <div class="section-head engineer-list-head">
        <h2>Список инженеров и статистика</h2>
        <div class="engineer-list-actions">
          <label class="check inactive-toggle"><input v-model="showInactive" type="checkbox" /> Показать удалённые учётные записи</label>
          <button class="primary" type="button" @click="openCreateForm">Добавить инженера</button>
        </div>
      </div>
      <p v-if="loading" class="muted">Загрузка данных…</p>
      <div v-else class="table-scroll">
        <table class="engineer-table">
          <thead>
            <tr>
              <th>Инженер</th>
              <th>Логин</th>
              <th>Состояние</th>
              <th>Всего заявок</th>
              <th>Выполнено</th>
              <th>В работе</th>
              <th>Новые</th>
              <th>Отменено</th>
              <th>Просрочено</th>
              <th>Среднее время выполнения</th>
              <th>Доля выполнения</th>
              <th>Действия</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="engineer in visibleUsers" :key="engineer.id" :class="{ 'inactive-engineer': !engineer.isActive }">
              <td><strong>{{ engineer.fullName }}</strong><small class="cell-subtitle">В системе с {{ engineer.createdAt ? new Date(engineer.createdAt).toLocaleDateString('ru-RU') : '—' }}</small></td>
              <td>{{ engineer.login }}</td>
              <td><span class="account-state" :class="engineer.isActive ? 'state-active' : 'state-inactive'">{{ engineer.isActive ? 'Активен' : 'Удалён' }}</span></td>
              <td>{{ engineer.totalTickets }}</td>
              <td><strong class="green-value">{{ engineer.completedTickets }}</strong></td>
              <td>{{ engineer.inProgressTickets }}</td>
              <td>{{ engineer.newTickets }}</td>
              <td>{{ engineer.cancelledTickets }}</td>
              <td><strong :class="Number(engineer.overdueTickets) ? 'red-value' : ''">{{ engineer.overdueTickets }}</strong></td>
              <td>{{ formatDuration(engineer.averageCompletionMinutes) }}</td>
              <td>{{ completionRate(engineer) }}%</td>
              <td>
                <div class="engineer-actions">
                  <button class="secondary small" :disabled="!engineer.isActive" @click="openEdit(engineer)">Изменить</button>
                  <button v-if="engineer.isActive" class="danger small" :title="Number(engineer.activeTickets) > 0 ? 'Сначала переназначьте активные заявки' : 'Деактивировать учётную запись'" @click="deactivate(engineer)">Удалить</button>
                  <button v-else class="secondary small" @click="restore(engineer)">Восстановить</button>
                </div>
              </td>
            </tr>
            <tr v-if="visibleUsers.length === 0"><td colspan="12" class="empty">{{ showInactive ? 'Инженеры ещё не зарегистрированы.' : 'Нет активных инженеров.' }}</td></tr>
          </tbody>
        </table>
      </div>
      <p class="muted engineer-note">Статистика рассчитывается по заявкам в базе данных. Среднее время — от назначения инженеру до закрытия заявки. Удаление выполняется деактивацией: история работ и связи с заявками сохраняются.</p>
    </section>

    <div v-if="showCreateForm" class="modal-backdrop" @click.self="closeCreateForm">
      <section class="panel modal-card engineer-create-modal" role="dialog" aria-modal="true" aria-labelledby="engineer-create-title">
        <div class="section-head">
          <h2 id="engineer-create-title">Добавить инженера</h2>
          <button class="secondary small" type="button" :disabled="saving" @click="closeCreateForm">Закрыть</button>
        </div>
        <form class="form-grid" @submit.prevent="create">
          <label>ФИО<input v-model.trim="createForm.fullName" required maxlength="100" placeholder="Фамилия Имя Отчество" /></label>
          <label>Логин<input v-model.trim="createForm.login" required maxlength="50" autocomplete="off" placeholder="например, engineer2" /></label>
          <label class="wide">Временный пароль<input v-model="createForm.password" type="password" minlength="8" required autocomplete="new-password" placeholder="Не менее 8 символов" /></label>
          <div class="wide modal-actions">
            <button type="button" class="secondary" :disabled="saving" @click="closeCreateForm">Отмена</button>
            <button class="primary" :disabled="saving">{{ saving ? 'Создание…' : 'Создать учётную запись' }}</button>
          </div>
        </form>
      </section>
    </div>

    <div v-if="showEdit" class="modal-backdrop" @click.self="showEdit = false">
      <section class="panel modal-card engineer-edit-modal" role="dialog" aria-modal="true" aria-labelledby="engineer-edit-title">
        <div class="section-head"><h2 id="engineer-edit-title">Редактирование инженера</h2><button class="secondary small" @click="showEdit = false">Закрыть</button></div>
        <form class="form-grid" @submit.prevent="saveEdit">
          <label>ФИО<input v-model.trim="editForm.fullName" required maxlength="100" /></label>
          <label>Логин<input v-model.trim="editForm.login" required maxlength="50" autocomplete="off" /></label>
          <label class="wide">Новый пароль <span class="muted">(оставь пустым, чтобы не менять)</span><input v-model="editForm.password" type="password" minlength="8" autocomplete="new-password" /></label>
          <div class="wide modal-actions"><button type="button" class="secondary" @click="showEdit = false">Отмена</button><button class="primary" :disabled="saving">{{ saving ? 'Сохранение…' : 'Сохранить изменения' }}</button></div>
        </form>
      </section>
    </div>
  </main>
</template>

<style scoped>
.engineers-page{gap:1.1rem}
.engineer-stats{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:1rem}
.stat-card{display:grid;gap:.2rem;padding:1rem 1.15rem}
.stat-card span{font-size:.84rem;color:var(--muted)}
.stat-card strong{font-size:1.9rem;line-height:1.25}
.stat-card small,.cell-subtitle{font-size:.75rem;color:var(--muted)}
.green-value{color:#15803d}.red-value{color:#b91c1c}
.engineer-list-head{margin-bottom:1rem}
.inactive-toggle{font-size:.86rem;color:var(--muted)}
.inactive-engineer{opacity:.68;background:#f8fafc}
.account-state{display:inline-block;border-radius:20px;padding:.2rem .55rem;font-size:.75rem;font-weight:700;white-space:nowrap}
.state-active{background:#dcfce7;color:#166534}.state-inactive{background:#e2e8f0;color:#475569}
.engineer-table{min-width:1200px}
.engineer-table td:first-child strong,.cell-subtitle{display:block}
.engineer-actions{display:flex;gap:.35rem;flex-wrap:wrap}
.engineer-note{font-size:.8rem;margin:.9rem 0 0}
.engineer-create-modal,.engineer-edit-modal{width:min(680px,100%)}
.engineer-list-actions{display:flex;align-items:center;gap:.8rem;flex-wrap:wrap}
@media(max-width:900px){.engineer-stats{grid-template-columns:repeat(2,minmax(0,1fr))}}
@media(max-width:700px){.engineer-list-head,.engineer-list-actions{align-items:flex-start;flex-direction:column}}
@media(max-width:540px){.engineer-stats{grid-template-columns:1fr 1fr}.stat-card strong{font-size:1.5rem}.engineer-list-actions{width:100%}.engineer-list-actions button{width:100%}}
</style>
