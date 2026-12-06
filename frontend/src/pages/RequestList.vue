<script setup>
import { computed, onMounted, onBeforeUnmount, ref, nextTick } from 'vue'
import { getTickets, createTicket, assignTicket, changeTicketStatus } from '../api/tickets.js'
import { apiGet, getCurrentUser } from '../services/api.js'
import { addStreetBasemap, KAZAN_CENTER } from '../services/mapLayers.js'

const user = getCurrentUser()
const isAdmin = user?.role === 'Admin'
const items = ref([])
const atms = ref([])
const engineers = ref([])
const routeEngineerId = ref(isAdmin ? '' : String(user?.id || ''))
const routeData = ref(null)
const loading = ref(false)
const routeLoading = ref(false)
const saving = ref(false)
const error = ref('')
const formError = ref('')
const message = ref('')
const showCompleted = ref(false)
const showForm = ref(false)
const scheduleEstimate = ref(null)
const estimateLoading = ref(false)

const issueTypes = ref([])

const form = ref({ title: '', type: 'Repair', atmId: '', faultTypeId: '', description: '' })
const visibleIssueTypes = computed(() => issueTypes.value.filter(item => item.requestType === form.value.type))
const visibleItems = computed(() => items.value.filter(ticket =>
  showCompleted.value || !['Closed', 'Cancelled'].includes(ticket.status)
))
const currentRouteEngineer = computed(() => engineers.value.find(engineer => String(engineer.id) === String(routeEngineerId.value)))

let map = null
let markers = []
let routeLine = null
let routeStopMarkers = []
const types = { Scheduled: 'Плановое ТО', Repair: 'Ремонт' }
const statuses = { New: 'Новая', InProgress: 'В работе', Closed: 'Выполнена', Cancelled: 'Отменена' }

function formatDateTime(value) {
  if (!value) return '—'
  return new Intl.DateTimeFormat('ru-RU', {
    timeZone: 'Europe/Moscow', dateStyle: 'short', timeStyle: 'short'
  }).format(new Date(value))
}

async function load() {
  loading.value = true
  error.value = ''
  const requests = [getTickets(), apiGet('/atms')]
  if (isAdmin) requests.push(apiGet('/users'), apiGet('/tickets/fault-types'))
  const results = await Promise.allSettled(requests)
  const failures = []

  if (results[0].status === 'fulfilled') {
    const received = results[0].value
    // API ограничивает инженера его собственными заявками; дополнительная
    // проверка на клиенте не позволяет отобразить чужие данные при ошибке API.
    items.value = isAdmin ? received : received.filter(ticket => Number(ticket.assigneeUserId) === Number(user?.id))
  } else failures.push(`Заявки: ${results[0].reason?.message || 'ошибка загрузки'}`)

  if (results[1].status === 'fulfilled') atms.value = results[1].value
  else failures.push(`Банкоматы: ${results[1].reason?.message || 'ошибка загрузки'}`)

  if (isAdmin && results[2]) {
    if (results[2].status === 'fulfilled') {
      engineers.value = results[2].value.filter(item => item.role === 'Engineer' && item.isActive)
      if (!routeEngineerId.value && engineers.value.length) routeEngineerId.value = String(engineers.value[0].id)
    } else failures.push(`Список инженеров: ${results[2].reason?.message || 'ошибка загрузки'}`)
  }

  if (isAdmin && results[3]) {
    if (results[3].status === 'fulfilled') {
      issueTypes.value = results[3].value
      if (showForm.value && !form.value.faultTypeId) {
        const firstFault = issueTypes.value.find(item => item.requestType === form.value.type)
        if (firstFault) form.value.faultTypeId = String(firstFault.id)
      }
    }
    else failures.push(`Справочник неисправностей: ${results[3].reason?.message || 'ошибка загрузки'}`)
  }

  error.value = failures.join('. ')
  await nextTick()
  await drawMap()
  loading.value = false

  // Для инженера маршрут всегда рассчитывается по его личным активным заявкам.
  // Администратор рассчитывает маршрут выбранного в списке специалиста.
  if (!isAdmin && user?.id) await calculateRoute()
  else if (isAdmin && routeEngineerId.value) await calculateRoute()
}

async function calculateRoute() {
  const engineerId = isAdmin ? routeEngineerId.value : String(user?.id || '')
  if (!engineerId) {
    routeData.value = null
    await drawMap()
    return
  }
  routeLoading.value = true
  error.value = ''
  try {
    routeData.value = await apiGet(`/routes/optimize/${encodeURIComponent(engineerId)}`)
    await drawMap()
  } catch (e) {
    routeData.value = null
    error.value = `Не удалось рассчитать маршрут: ${e.message}`
    await drawMap()
  } finally {
    routeLoading.value = false
  }
}

async function refreshEstimate() {
  if (!isAdmin || !showForm.value || !form.value.faultTypeId) { scheduleEstimate.value = null; return }
  estimateLoading.value = true
  scheduleEstimate.value = null
  try {
    scheduleEstimate.value = await apiGet(`/tickets/estimate?faultTypeId=${encodeURIComponent(form.value.faultTypeId)}`)
  } catch (e) {
    error.value = `Не удалось рассчитать срок выполнения: ${e.message}`
  } finally {
    estimateLoading.value = false
  }
}

async function openForm() {
  form.value = { title: '', type: 'Repair', atmId: '', faultTypeId: '', description: '' }
  const first = issueTypes.value.find(item => item.requestType === 'Repair')
  form.value.faultTypeId = first ? String(first.id) : ''
  formError.value = ''
  showForm.value = true
  await refreshEstimate()
}

function handleTypeChange() {
  const first = visibleIssueTypes.value[0]
  form.value.faultTypeId = first ? String(first.id) : ''
  if (form.value.type === 'Scheduled' && form.value.title.trim().length < 5) form.value.title = 'Плановое ТО'
  if (form.value.type === 'Repair' && form.value.title.trim() === 'Плановое ТО') form.value.title = ''
  formError.value = ''
  refreshEstimate()
}

async function create() {
  error.value = ''
  formError.value = ''
  message.value = ''

  if (!form.value.atmId) {
    formError.value = 'Выберите банкомат.'
    return
  }

  let title = form.value.title.trim()
  // «ТО» — распространённое сокращение в теме, но БД требует не менее
  // пяти символов. Для планового обслуживания нормализуем его автоматически.
  if (form.value.type === 'Scheduled' && title.length < 5) {
    title = 'Плановое ТО'
    form.value.title = title
  }

  if (title.length < 5) {
    formError.value = 'Тема заявки должна содержать не менее 5 символов.'
    return
  }
  if (form.value.description.trim().length < 10) {
    formError.value = 'Описание должно содержать не менее 10 символов.'
    return
  }
  if (!form.value.faultTypeId) {
    formError.value = 'Выберите неисправность или вид работ из справочника.'
    return
  }
  if (!scheduleEstimate.value) {
    formError.value = 'Не удалось рассчитать норматив и срок. Повторите выбор вида работ.'
    return
  }

  saving.value = true
  try {
    const created = await createTicket({
      title,
      type: form.value.type,
      atmId: Number(form.value.atmId),
      description: form.value.description.trim(),
      faultTypeId: Number(form.value.faultTypeId)
    })
    message.value = `Заявка ${created.number || ''} создана ${formatDateTime(created.createdAt)}. Выполнить до ${formatDateTime(created.dueDate)}.`
    showForm.value = false
    scheduleEstimate.value = null
    await load()
  } catch (e) {
    formError.value = e.message || 'Не удалось создать заявку.'
  } finally {
    saving.value = false
  }
}

async function assign(item, event) {
  const engineerId = Number(event.target.value)
  if (!engineerId) return
  try {
    await assignTicket(item.id, engineerId)
    message.value = 'Инженер назначен.'
    await load()
  } catch (e) { error.value = e.message }
}

async function updateStatus(item, nextStatus) {
  try {
    await changeTicketStatus(item.id, nextStatus)
    message.value = nextStatus === 'InProgress' ? 'Заявка принята в работу.' :
      nextStatus === 'Closed' ? 'Заявка отмечена как выполненная.' : 'Заявка отменена.'
    await load()
  } catch (e) { error.value = e.message }
}

function clearMapLayers() {
  markers.forEach(marker => marker.remove())
  markers = []
  routeStopMarkers.forEach(marker => marker.remove())
  routeStopMarkers = []
  if (routeLine) { routeLine.remove(); routeLine = null }
}

async function drawMap() {
  await nextTick()
  if (!map || !window.L) return
  clearMapLayers()

  const ticketAtmIds = new Set(visibleItems.value.map(ticket => Number(ticket.atmId)))
  for (const atm of atms.value) {
    if (!ticketAtmIds.has(Number(atm.id)) || atm.latitude == null || atm.longitude == null) continue
    const linked = visibleItems.value.filter(ticket => Number(ticket.atmId) === Number(atm.id))
    const color = ({ Operational: '#16a34a', NeedsMaintenance: '#d97706', UnderRepair: '#2563eb', OutOfService: '#dc2626' })[atm.status] || '#64748b'
    const marker = window.L.circleMarker([Number(atm.latitude), Number(atm.longitude)], {
      radius: 7, color, fillColor: color, fillOpacity: 0.9
    }).addTo(map)
    marker.bindPopup(`<b>${escapeHtml(atm.number)}</b><br>${escapeHtml(atm.address)}<br>Заявок: ${linked.length}`)
    markers.push(marker)
  }

  const stops = routeData.value?.stops || []
  if (stops.length) {
    const coordinates = stops.map(stop => [Number(stop.latitude), Number(stop.longitude)])
    if (coordinates.length >= 2) {
      routeLine = window.L.polyline(coordinates, { color: '#2563eb', weight: 5, opacity: 0.85 }).addTo(map)
    }
    for (const stop of stops) {
      const marker = window.L.circleMarker([Number(stop.latitude), Number(stop.longitude)], {
        radius: 12, color: '#1d4ed8', fillColor: '#2563eb', fillOpacity: 1, weight: 2
      }).addTo(map)
      marker.bindTooltip(String(stop.sequence), { permanent: true, direction: 'center', className: 'route-order-tooltip', opacity: 1 })
      marker.bindPopup(`<b>${escapeHtml(stop.sequence + '. ' + stop.atmNumber)}</b><br>${escapeHtml(stop.address)}<br>${escapeHtml(stop.workDescription || '')}`)
      routeStopMarkers.push(marker)
    }
    if (routeLine) map.fitBounds(routeLine.getBounds().pad(0.15))
    else map.setView(coordinates[0], 14)
  } else if (markers.length) {
    map.fitBounds(window.L.featureGroup(markers).getBounds().pad(0.15))
  } else {
    map.setView(KAZAN_CENTER, 11)
  }
}

function escapeHtml(value) {
  return String(value ?? '').replace(/[&<>"']/g, char => ({
    '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
  })[char])
}

onMounted(async () => {
  if (window.L) {
    map = window.L.map('ticket-map').setView(KAZAN_CENTER, 11)
    addStreetBasemap(map)
  }
  await load()
})

onBeforeUnmount(() => {
  if (map) { map.remove(); map = null }
})
</script>

<template>
  <main class="page stack">
    <header class="page-title">
      <div><h1>Заявки на обслуживание</h1><p>{{ isAdmin ? 'Создание заявок, назначение инженеров и оптимизация маршрутов' : 'Ваши заявки и автоматически рассчитанный маршрут обслуживания' }}</p></div>
      <button class="secondary" @click="load">Обновить</button>
    </header>

    <p v-if="error" class="alert error">{{ error }}</p>
    <p v-if="message" class="alert success">{{ message }}</p>

    <section class="panel route-controls">
      <label v-if="isAdmin" class="route-engineer-select">Специалист для расчёта маршрута
        <select v-model="routeEngineerId" @change="calculateRoute">
          <option value="" disabled>Выберите инженера</option>
          <option v-for="engineer in engineers" :key="engineer.id" :value="String(engineer.id)">{{ engineer.fullName }}</option>
        </select>
      </label>
      <div v-else class="route-engineer-info">
        <b>Маршрут инженера</b>
        <span class="muted">{{ user?.fullName || 'Ваши назначенные заявки' }}</span>
      </div>
      <div class="section-actions">
        <button class="primary" :disabled="routeLoading || (isAdmin && !routeEngineerId)" @click="calculateRoute">
          {{ routeLoading ? 'Рассчитываем маршрут…' : 'Рассчитать маршрут' }}
        </button>
      </div>
      <p class="muted wide">{{ isAdmin ? 'Маршрут рассчитывается по активным заявкам выбранного специалиста.' : 'Маршрут автоматически рассчитывается по вашим активным заявкам. Чужие заявки недоступны.' }}</p>
    </section>

    <section v-if="routeData" class="panel route-result-panel">
      <div class="section-head"><div><h2>Оптимизированная последовательность обслуживания</h2><p class="muted">{{ isAdmin ? (currentRouteEngineer?.fullName || 'Выбранный инженер') : 'Ваши назначенные заявки' }}</p></div></div>
      <div class="route-metrics">
        <article><span>Остановок</span><strong>{{ routeData.stops?.length || 0 }}</strong></article>
        <article><span>Расстояние</span><strong>{{ Number(routeData.totalDistanceKm || 0).toFixed(1) }} км</strong></article>
        <article><span>Переезды</span><strong>{{ routeData.totalTravelMinutes || 0 }} мин.</strong></article>
        <article><span>Работы</span><strong>{{ routeData.totalServiceMinutes || 0 }} мин.</strong></article>
        <article><span>Общая длительность</span><strong>{{ routeData.totalDurationMinutes || 0 }} мин.</strong></article>
      </div>
      <p class="muted">Время переездов в модели: {{ Number(routeData.objectiveValue || 0).toFixed(2) }} мин.; исходная очередность: {{ Number(routeData.baselineObjectiveValue || 0).toFixed(2) }} мин.; сокращение времени переездов: {{ Number(routeData.improvementPercent || 0).toFixed(1) }}%.</p>
      <p class="muted">{{ routeData.isGloballyOptimal ? 'Найден глобально оптимальный маршрут точным методом.' : 'Найдено улучшенное решение; глобальная оптимальность для этого числа остановок не гарантируется.' }} {{ routeData.optimizationMethod }}</p>
      <p v-if="routeData.excludedWithoutCoordinates" class="alert">Не включено в маршрут из-за отсутствия координат: {{ routeData.excludedWithoutCoordinates }}. На главной странице координаты определяются автоматически.</p>
      <div class="table-scroll">
        <table>
          <thead><tr><th>Порядок</th><th>Банкомат</th><th>Заявки</th><th>Работы</th><th>Переезд, мин.</th><th>Обслуживание, мин.</th><th>Завершение, мин.</th></tr></thead>
          <tbody>
            <tr v-for="stop in routeData.stops" :key="stop.atmId">
              <td><b>{{ stop.sequence }}</b></td><td>{{ stop.atmNumber }}<small class="muted block">{{ stop.address }}</small></td><td>{{ stop.ticketNumbers || 'Плановое ТО' }}</td><td>{{ stop.workDescription || 'Техническое обслуживание' }}</td><td>{{ stop.travelMinutes }}</td><td>{{ stop.repairMinutes }}</td><td>{{ stop.completionMinutes }}</td>
            </tr>
            <tr v-if="!routeData.stops?.length"><td colspan="7" class="empty">Нет активных назначенных заявок или координат для построения маршрута.</td></tr>
          </tbody>
        </table>
      </div>
    </section>

    <section class="panel">
      <div class="section-head">
        <div><h2>Карта заявок и маршрута</h2><p class="muted">На карте отмечены банкоматы с заявками. Нумерация показывает последовательность маршрута.</p></div>
      </div>
      <div id="ticket-map" class="map-view"></div>
    </section>

    <section class="panel">
      <div class="section-head">
        <div><h2>Список заявок</h2><p class="muted">Показано: {{ visibleItems.length }}</p></div>
        <div class="section-actions">
          <label class="check"><input v-model="showCompleted" type="checkbox" @change="drawMap"/> Показать выполненные и отменённые</label>
          <button v-if="isAdmin" class="primary" @click="openForm">Добавить заявку</button>
          <button class="secondary" @click="load">Обновить список</button>
        </div>
      </div>

      <p v-if="loading">Загрузка заявок…</p>
      <div v-else class="table-scroll">
        <table>
          <thead><tr><th>Номер</th><th>Банкомат</th><th>Адрес</th><th>Неисправность / работы</th><th>Норматив, мин.</th><th>Тип</th><th>Статус</th><th>Создана</th><th>Выполнить до</th><th>{{ isAdmin ? 'Инженер' : 'Действия' }}</th></tr></thead>
          <tbody>
            <tr v-for="ticket in visibleItems" :key="ticket.id">
              <td><b>{{ ticket.number }}</b></td><td>#{{ ticket.atmId }}</td><td>{{ ticket.atmAddress }}</td>
              <td>{{ ticket.title }}<small v-if="ticket.faultType" class="muted block">{{ ticket.faultType }}</small><small v-if="ticket.description" class="muted block">{{ ticket.description }}</small></td>
              <td>{{ ticket.repairMinutes ?? '—' }}</td><td>{{ types[ticket.type] || ticket.type }}</td><td>{{ statuses[ticket.status] || ticket.status }}</td>
              <td>{{ formatDateTime(ticket.createdAt) }}</td><td>{{ formatDateTime(ticket.dueDate) }}</td>
              <td>
                <select v-if="isAdmin" :value="ticket.assigneeUserId || ''" @change="assign(ticket, $event)">
                  <option value="" disabled>Назначить</option>
                  <option v-for="engineer in engineers" :key="engineer.id" :value="engineer.id">{{ engineer.fullName }}</option>
                </select>
                <div v-else class="section-actions">
                  <button v-if="ticket.status === 'New'" class="primary small" @click="updateStatus(ticket, 'InProgress')">Взять в работу</button>
                  <template v-else-if="ticket.status === 'InProgress'">
                    <button class="primary small" @click="updateStatus(ticket, 'Closed')">Выполнено</button>
                    <button class="danger small" @click="updateStatus(ticket, 'Cancelled')">Отменить</button>
                  </template>
                  <span v-else class="muted">{{ statuses[ticket.status] || ticket.status }}</span>
                </div>
              </td>
            </tr>
            <tr v-if="!visibleItems.length"><td colspan="10" class="empty">{{ isAdmin ? 'Заявок в выбранном представлении нет' : 'Вам пока не назначены заявки в выбранном представлении' }}</td></tr>
          </tbody>
        </table>
      </div>
    </section>

    <div v-if="showForm" class="modal-backdrop" @click.self="showForm = false">
      <section class="panel modal-card">
        <div class="section-head"><h2>Создать заявку</h2><button class="secondary small" @click="showForm = false">Закрыть</button></div>
        <form class="form-grid" @submit.prevent="create">
          <label>Банкомат
            <select v-model="form.atmId" required>
              <option value="" disabled>Выберите банкомат</option>
              <option v-for="atm in atms.filter(item => !item.deletedAt)" :key="atm.id" :value="String(atm.id)">{{ atm.number }} — {{ atm.address }}</option>
            </select>
          </label>
          <label>Тип заявки<select v-model="form.type" @change="handleTypeChange"><option value="Repair">Ремонт</option><option value="Scheduled">Плановое ТО</option></select></label>
          <label class="wide">Неисправность / вид работ
            <select v-model="form.faultTypeId" @change="refreshEstimate"><option value="" disabled>Выберите вид работ</option><option v-for="issue in visibleIssueTypes" :key="issue.id" :value="String(issue.id)">{{ issue.name }} — {{ issue.standardRepairMinutes }} мин.</option></select>
          </label>
          <div class="wide norm-box">
            <b>Время создания и срок выполнения</b>
            <p v-if="estimateLoading" class="muted">Рассчитываем срок…</p>
            <template v-else-if="scheduleEstimate">
              <p>Создана: <b>{{ formatDateTime(scheduleEstimate.createdAt) }}</b></p>
              <p>Норматив: <b>{{ scheduleEstimate.repairMinutes }} мин.</b></p>
              <p>Выполнить до: <b>{{ formatDateTime(scheduleEstimate.dueDate) }}</b></p>
              <small class="muted">График обслуживания: понедельник–пятница, 09:00–18:00 по московскому времени. Остаток работ переносится на следующий рабочий день.</small>
            </template>
          </div>
          <label class="wide">Тема заявки<input v-model.trim="form.title" required maxlength="80" placeholder="Например, Плановое ТО"/></label>
          <label class="wide">Описание<textarea v-model.trim="form.description" rows="3" required maxlength="500" placeholder="Опишите неисправность или необходимые работы"/></label>
          <p v-if="formError" class="alert error wide">{{ formError }}</p>
          <div class="wide modal-actions"><button type="button" class="secondary" @click="showForm = false">Отмена</button><button class="primary" :disabled="saving || estimateLoading || !scheduleEstimate">{{ saving ? 'Создание…' : 'Создать заявку' }}</button></div>
        </form>
      </section>
    </div>
  </main>
</template>
