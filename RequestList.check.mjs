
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

const issueTypes = [
  { name: 'Сбой программного обеспечения', minutes: 30 },
  { name: 'Проблема связи с процессинговым центром', minutes: 40 },
  { name: 'Неисправность дисплея или клавиатуры', minutes: 45 },
  { name: 'Неисправность картридера', minutes: 60 },
  { name: 'Сбой электропитания', minutes: 60 },
  { name: 'Неисправность диспенсера', minutes: 120 },
  { name: 'Замятие банкнот', minutes: 45 },
  { name: 'Плановое техническое обслуживание', minutes: 90 }
]

const form = ref({ title: '', type: 'Repair', atmId: '', faultType: issueTypes[0].name, description: '' })
const visibleIssueTypes = computed(() => form.value.type === 'Scheduled'
  ? issueTypes.filter(item => item.name === 'Плановое техническое обслуживание')
  : issueTypes.filter(item => item.name !== 'Плановое техническое обслуживание'))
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
  if (isAdmin) requests.push(apiGet('/users'))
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
  if (!isAdmin || !showForm.value) return
  estimateLoading.value = true
  scheduleEstimate.value = null
  try {
    const query = encodeURIComponent(form.value.faultType)
    scheduleEstimate.value = await apiGet(`/tickets/estimate?faultType=${query}`)
  } catch (e) {
    error.value = `Не удалось рассчитать срок выполнения: ${e.message}`
  } finally {
    estimateLoading.value = false
  }
}

async function openForm() {
  form.value = { title: '', type: 'Repair', atmId: '', faultType: issueTypes[0].name, description: '' }
  formError.value = ''
  showForm.value = true
  await refreshEstimate()
}

function handleTypeChange() {
  if (form.value.type === 'Scheduled') {
    form.value.faultType = 'Плановое техническое обслуживание'
    // Для планового ТО подставляем корректную тему, если пользователь
    // ещё не ввёл её или указал короткое сокращение вроде «ТО».
    if (form.value.title.trim().length < 5) form.value.title = 'Плановое ТО'
  } else {
    if (form.value.faultType === 'Плановое техническое обслуживание') form.value.faultType = issueTypes[0].name
    if (form.value.title.trim() === 'Плановое ТО') form.value.title = ''
  }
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
      faultType: form.value.faultType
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
