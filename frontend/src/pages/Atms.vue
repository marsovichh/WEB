<script setup>
import { computed, onMounted, onBeforeUnmount, ref, nextTick } from 'vue'
import { apiGet, apiPost, apiDelete, apiPatch, getCurrentUser } from '../services/api.js'
import { getTickets } from '../api/tickets.js'
import { addStreetBasemap, KAZAN_CENTER } from '../services/mapLayers.js'

const user = getCurrentUser()
const isAdmin = user?.role === 'Admin'
const items = ref([])
const tickets = ref([])
const includeDeleted = ref(false)
const loading = ref(false)
const saving = ref(false)
const editing = ref(false)
const error = ref('')
const message = ref('')
const geocodingProgress = ref('')
const geocodingWarning = ref('')
const showForm = ref(false)
const showEditForm = ref(false)
const editingAtm = ref(null)
const form = ref({ number: '', model: '', address: '', maintenanceIntervalDays: 30 })
const editForm = ref({ number: '', model: '', address: '', maintenanceIntervalDays: 30 })

let map = null
let markers = []
let lastGeocodeRequestAt = 0
let geocodingQueueRunning = false
let automaticGeocodingStarted = false
const geocodeCache = new Map()
const STATUS_COLORS = {
  Operational: '#16a34a',
  NeedsMaintenance: '#d97706',
  UnderRepair: '#2563eb',
  OutOfService: '#dc2626'
}

const activeItems = computed(() => items.value.filter(item => !item.deletedAt))
const unlocatedItems = computed(() => activeItems.value.filter(item => !hasCoordinates(item)))
const stats = computed(() => ({
  total: activeItems.value.length,
  operational: activeItems.value.filter(item => item.status === 'Operational').length,
  attention: activeItems.value.filter(item => ['NeedsMaintenance', 'UnderRepair'].includes(item.status)).length,
  out: activeItems.value.filter(item => item.status === 'OutOfService').length,
  overdue: activeItems.value.filter(item => item.nextMaintenanceDate && new Date(item.nextMaintenanceDate) < new Date()).length,
  completedTickets: tickets.value.filter(ticket => ticket.status === 'Closed').length,
  activeTickets: tickets.value.filter(ticket => ['New', 'InProgress'].includes(ticket.status)).length
}))

function hasCoordinates(item) {
  if (item.latitude === null || item.latitude === undefined || item.longitude === null || item.longitude === undefined) return false
  const latitude = Number(item.latitude)
  const longitude = Number(item.longitude)
  if (!Number.isFinite(latitude) || !Number.isFinite(longitude)) return false
  // В этой системе обслуживается Казань. Старые демонстрационные координаты
  // из другого города также автоматически пересчитываются по сохранённому адресу.
  return latitude >= 55.50 && latitude <= 56.10 && longitude >= 48.60 && longitude <= 49.60
}

function wait(ms) {
  return new Promise(resolve => window.setTimeout(resolve, ms))
}

function cleanImportedAddress(address) {
  let value = String(address || '').replace(/\u00a0/g, ' ').trim()
  value = value.replace(/^(?:г\.?\s*)?Казань\s*,?\s*/i, '')
  // Торговые центры и арендаторы помогают человеку, но мешают распознаванию
  // адреса здания. Для координат используем улицу и номер дома.
  value = value.replace(/,\s*(?:ТРК|ТРЦ|ТЦ|ТК|гипермаркет|гостиница|отель|МФК|ДО\s|Millenium Clinic|METRO|Лента|Лемана Про|Бахетле|Eurospar|Park House|KazanMall|XL\b|Франт).*$/i, '')
  return value.trim().replace(/\s+/g, ' ')
}

function getStructuredStreet(address) {
  const cleaned = cleanImportedAddress(address)
  const parts = cleaned.split(',').map(part => part.trim()).filter(Boolean)
  if (!parts.length) return ''

  const road = parts[0]
    .replace(/^(?:ул\.?|улица)\s*/i, '')
    .trim()
  const houseMatch = cleaned.match(/(?:^|,)\s*(?:д\.?|дом)\s*([\d]+[а-яa-z]?(?:[/-][\d]+[а-яa-z]?)?)/i)
    || cleaned.match(/(?:^|,)\s*([\d]+[а-яa-z]?(?:[/-][\d]+[а-яa-z]?)?)\s*$/i)
  if (!road) return ''
  const house = houseMatch?.[1] || ''
  const corpus = cleaned.match(/корп(?:ус)?\.?\s*([\d]+[а-яa-z]?)/i)?.[1]
  return [house, road, corpus ? `корпус ${corpus}` : ''].filter(Boolean).join(' ').trim()
}

function isInsideKazan(latitude, longitude) {
  return latitude >= 55.50 && latitude <= 56.10 && longitude >= 48.60 && longitude <= 49.60
}

async function requestNominatim(url) {
  const elapsed = Date.now() - lastGeocodeRequestAt
  if (elapsed < 1100) await wait(1100 - elapsed)

  lastGeocodeRequestAt = Date.now()
  const controller = new AbortController()
  const timeoutId = window.setTimeout(() => controller.abort(), 15000)
  let response
  try {
    response = await fetch(url.toString(), {
      headers: { 'Accept-Language': 'ru' },
      signal: controller.signal
    })
  } catch (fetchError) {
    if (fetchError?.name === 'AbortError') throw new Error('Сервис адресного поиска не ответил за 15 секунд.')
    throw new Error('Не удалось связаться с сервисом адресного поиска.')
  } finally {
    window.clearTimeout(timeoutId)
  }

  if (response.status === 429) throw new Error('Сервис адресного поиска временно ограничил запросы. Повторите попытку позднее.')
  if (response.status === 403) throw new Error('Сервис адресного поиска временно отклонил запрос. Повторите попытку позднее.')
  if (!response.ok) throw new Error(`Сервис адресного поиска вернул HTTP ${response.status}.`)
  const results = await response.json()
  return Array.isArray(results) ? results : []
}

function buildNominatimBaseUrl() {
  const url = new URL('https://nominatim.openstreetmap.org/search')
  url.searchParams.set('format', 'jsonv2')
  url.searchParams.set('limit', '5')
  url.searchParams.set('countrycodes', 'ru')
  url.searchParams.set('addressdetails', '1')
  // Расширенная область вокруг всей Казани. Viewbox используется как
  // предпочтительная область, а не как жёсткий фильтр (bounded=1).
  url.searchParams.set('viewbox', '48.60,56.10,49.60,55.50')
  url.searchParams.set('bounded', '0')
  return url
}

async function geocodeAddress(address) {
  const normalizedAddress = String(address || '').trim()
  if (!normalizedAddress) throw new Error('Не указан адрес банкомата.')
  const cacheKey = normalizedAddress.toLocaleLowerCase('ru-RU')
  if (geocodeCache.has(cacheKey)) return geocodeCache.get(cacheKey)

  const structuredStreet = getStructuredStreet(normalizedAddress)
  const cleanedAddress = cleanImportedAddress(normalizedAddress)
  const urls = []

  // Nominatim поддерживает отдельный структурированный поиск по улице,
  // городу, региону и стране. Он надёжнее длинного адреса с названием ТЦ.
  if (structuredStreet) {
    const structuredUrl = buildNominatimBaseUrl()
    structuredUrl.searchParams.set('street', structuredStreet)
    structuredUrl.searchParams.set('city', 'Казань')
    structuredUrl.searchParams.set('state', 'Республика Татарстан')
    structuredUrl.searchParams.set('country', 'Россия')
    urls.push(structuredUrl)
  }

  // Резервный свободный запрос по очищенной строке: нужен для адресов,
  // где улица или номер записаны нестандартно.
  const freeFormUrl = buildNominatimBaseUrl()
  freeFormUrl.searchParams.set('q', `${cleanedAddress}, Казань, Республика Татарстан, Россия`)
  urls.push(freeFormUrl)

  let lastNoMatch = true
  for (const url of urls) {
    const results = await requestNominatim(url)
    const candidate = results.find(result => {
      const latitude = Number(result.lat)
      const longitude = Number(result.lon)
      return Number.isFinite(latitude) && Number.isFinite(longitude) && isInsideKazan(latitude, longitude)
    })
    if (!candidate) continue

    const coordinates = { latitude: Number(candidate.lat), longitude: Number(candidate.lon) }
    geocodeCache.set(cacheKey, coordinates)
    return coordinates
  }

  if (lastNoMatch) {
    throw new Error('Адрес не найден в пределах Казани. Проверьте улицу и номер дома; название торгового центра можно убрать.')
  }
}

async function load() {
  loading.value = true
  error.value = ''
  const failures = []
  const [atmsResult, ticketsResult] = await Promise.allSettled([
    apiGet(`/atms?includeDeleted=${includeDeleted.value}`),
    getTickets()
  ])

  if (atmsResult.status === 'fulfilled') items.value = atmsResult.value
  else failures.push(`Банкоматы: ${atmsResult.reason?.message || 'ошибка загрузки'}`)
  if (ticketsResult.status === 'fulfilled') tickets.value = ticketsResult.value
  else failures.push(`Заявки: ${ticketsResult.reason?.message || 'ошибка загрузки'}`)

  error.value = failures.join('. ')
  await nextTick()
  drawMap()
  loading.value = false

  // Старые объекты геокодируются автоматически в фоне. Результаты сразу
  // сохраняются в БД, поэтому при следующих входах повторный поиск не нужен.
  if (isAdmin && atmsResult.status === 'fulfilled' && !automaticGeocodingStarted) {
    automaticGeocodingStarted = true
    void geocodeMissingAtms()
  }
}

async function geocodeMissingAtms() {
  if (!isAdmin || geocodingQueueRunning) return
  const queue = activeItems.value.filter(item => !hasCoordinates(item) && item.address)
  if (!queue.length) {
    geocodingWarning.value = ''
    return
  }

  geocodingQueueRunning = true
  geocodingWarning.value = ''
  const failures = []
  let completed = 0
  try {
    for (let index = 0; index < queue.length; index += 1) {
      const atm = queue[index]
      geocodingProgress.value = `Определяем координаты: ${index + 1} из ${queue.length}`
      try {
        const coordinates = await geocodeAddress(atm.address)
        await apiPatch(`/atms/${atm.id}/location`, coordinates)
        const localAtm = items.value.find(item => Number(item.id) === Number(atm.id))
        if (localAtm) Object.assign(localAtm, coordinates)
        completed += 1
      } catch (geocodeError) {
        failures.push(`${atm.number}: ${geocodeError?.message || 'адрес не найден'}`)
      }
    }
  } finally {
    geocodingProgress.value = ''
    geocodingQueueRunning = false
    geocodingWarning.value = failures.length
      ? `Не удалось определить координаты для ${failures.length} из ${queue.length}. ${failures.slice(0, 4).join('; ')}${failures.length > 4 ? '; …' : ''}`
      : ''
    await nextTick()
    drawMap()
    if (completed) message.value = `Координаты сохранены для ${completed} банкоматов.`
  }
}

function resetCreateForm() {
  form.value = { number: '', model: '', address: '', maintenanceIntervalDays: 30 }
}

async function create() {
  error.value = ''
  message.value = ''
  if (!form.value.number.trim() || !form.value.model.trim() || !form.value.address.trim()) {
    error.value = 'Заполните номер, модель и адрес банкомата.'
    return
  }

  saving.value = true
  try {
    const coordinates = await geocodeAddress(form.value.address.trim())
    await apiPost('/atms', {
      number: form.value.number.trim(),
      model: form.value.model.trim(),
      address: form.value.address.trim(),
      latitude: coordinates.latitude,
      longitude: coordinates.longitude,
      zoneId: 0,
      maintenanceIntervalDays: Number(form.value.maintenanceIntervalDays)
    })
    message.value = 'Банкомат добавлен и автоматически размещён на карте Казани.'
    showForm.value = false
    resetCreateForm()
    await load()
  } catch (e) {
    error.value = e.message || 'Не удалось добавить банкомат.'
  } finally {
    saving.value = false
  }
}

function openEdit(atm) {
  editingAtm.value = atm
  editForm.value = {
    number: atm.number || '',
    model: atm.model || '',
    address: atm.address || '',
    maintenanceIntervalDays: Number(atm.maintenanceIntervalDays || 30)
  }
  error.value = ''
  showEditForm.value = true
}

async function saveEdit() {
  if (!editingAtm.value) return
  error.value = ''
  message.value = ''
  if (!editForm.value.number.trim() || !editForm.value.model.trim() || !editForm.value.address.trim()) {
    error.value = 'Заполните номер, модель и адрес банкомата.'
    return
  }

  editing.value = true
  try {
    const addressChanged = editForm.value.address.trim() !== String(editingAtm.value.address || '').trim()
    let coordinates = null
    let clearCoordinates = false

    // Изменение модели/номера/интервала не должно блокироваться геокодером.
    // Геокодируем только новый адрес. Если поиск не удался, сохраняем карточку
    // с пустыми координатами; администратор сможет повторить поиск отдельно.
    if (addressChanged) {
      try {
        coordinates = await geocodeAddress(editForm.value.address.trim())
      } catch (geocodeError) {
        clearCoordinates = true
        geocodingWarning.value = `Адрес сохранится, но координаты не определены: ${geocodeError.message}`
      }
    }

    await apiPatch(`/atms/${editingAtm.value.id}/details`, {
      number: editForm.value.number.trim(),
      model: editForm.value.model.trim(),
      address: editForm.value.address.trim(),
      latitude: coordinates?.latitude ?? null,
      longitude: coordinates?.longitude ?? null,
      clearCoordinates,
      maintenanceIntervalDays: Number(editForm.value.maintenanceIntervalDays)
    })
    message.value = clearCoordinates
      ? `Данные банкомата ${editForm.value.number.trim()} сохранены. Координаты можно определить повторно.`
      : `Данные банкомата ${editForm.value.number.trim()} обновлены.`
    showEditForm.value = false
    editingAtm.value = null
    await load()
  } catch (e) {
    error.value = e.message || 'Не удалось сохранить изменения.'
  } finally {
    editing.value = false
  }
}

async function retryGeocoding() {
  await geocodeMissingAtms()
}

async function remove(item) {
  if (!confirm(`Удалить банкомат ${item.number}?`)) return
  try {
    await apiDelete(`/atms/${item.id}`)
    message.value = 'Банкомат перемещён в удалённые.'
    await load()
  } catch (e) { error.value = e.message }
}

async function restore(item) {
  try {
    await apiPatch(`/atms/${item.id}/restore`, {})
    message.value = 'Банкомат восстановлен.'
    await load()
  } catch (e) { error.value = e.message }
}

async function setStatus(item, event) {
  try {
    await apiPatch(`/atms/${item.id}/status`, { status: event.target.value })
    message.value = 'Технический статус обновлён.'
    await load()
  } catch (e) { error.value = e.message }
}

function date(value) {
  return value ? new Date(value).toLocaleDateString('ru-RU') : '—'
}

function clearMarkers() {
  markers.forEach(marker => marker.remove())
  markers = []
}

function drawMap() {
  if (!map || !window.L) return
  clearMarkers()
  for (const atm of activeItems.value) {
    if (!hasCoordinates(atm)) continue
    const color = STATUS_COLORS[atm.status] || '#64748b'
    const marker = window.L.circleMarker([Number(atm.latitude), Number(atm.longitude)], {
      radius: 8, color, fillColor: color, fillOpacity: 0.9
    }).addTo(map)
    marker.bindPopup(`<b>${escapeHtml(atm.number)}</b><br>${escapeHtml(atm.address)}<br>${escapeHtml(atm.status || '')}`)
    markers.push(marker)
  }
  if (markers.length) map.fitBounds(window.L.featureGroup(markers).getBounds().pad(0.15))
  else map.setView(KAZAN_CENTER, 11)
}

function escapeHtml(value) {
  return String(value ?? '').replace(/[&<>"']/g, char => ({
    '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
  })[char])
}

onMounted(async () => {
  if (window.L) {
    map = window.L.map('home-atm-map').setView(KAZAN_CENTER, 11)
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
      <div>
        <h1>Панель управления банкоматами</h1>
        <p>Состояние оборудования и расположение сети в Казани</p>
      </div>
    </header>

    <p v-if="error" class="alert error">{{ error }}</p>
    <p v-if="message" class="alert success">{{ message }}</p>

    <section class="stats-grid">
      <article class="stat-card"><span>Всего банкоматов</span><strong>{{ stats.total }}</strong><small>Активное оборудование</small></article>
      <article class="stat-card green"><span>В работе</span><strong>{{ stats.operational }}</strong><small>Работают штатно</small></article>
      <article class="stat-card amber"><span>Требуют внимания</span><strong>{{ stats.attention }}</strong><small>ТО или ремонт</small></article>
      <article class="stat-card red"><span>Неисправны</span><strong>{{ stats.out }}</strong><small>Выведены из эксплуатации</small></article>
      <article class="stat-card blue"><span>Активные заявки</span><strong>{{ stats.activeTickets }}</strong><small>Ожидают или выполняются</small></article>
      <article class="stat-card violet"><span>Заявки выполнены</span><strong>{{ stats.completedTickets }}</strong><small>Закрытые заявки</small></article>
      <article class="stat-card violet"><span>Просрочено ТО</span><strong>{{ stats.overdue }}</strong><small>Наступила дата обслуживания</small></article>
    </section>

    <section class="panel">
      <div class="section-head">
        <div><h2>Карта банкоматов Казани</h2><p class="muted">Маркеры окрашены по техническому состоянию оборудования</p></div>
        <div class="section-actions">
          <button v-if="isAdmin && unlocatedItems.length" class="secondary" :disabled="!!geocodingProgress" @click="retryGeocoding">{{ geocodingProgress ? 'Поиск координат…' : `Повторить поиск координат (${unlocatedItems.length})` }}</button>
          <button class="secondary" @click="load">Обновить карту</button>
        </div>
      </div>
      <div id="home-atm-map" class="map-view"></div>
      <p v-if="geocodingProgress" class="muted map-note">{{ geocodingProgress }}</p>
      <p v-else-if="geocodingWarning" class="alert error map-note">{{ geocodingWarning }}</p>
      <p v-else-if="unlocatedItems.length" class="muted map-note">Для {{ unlocatedItems.length }} банкомат(ов) координаты пока не найдены. Можно повторить поиск после проверки адресов.</p>
      <p v-else class="muted map-note">Все активные банкоматы с адресами отображаются на карте.</p>
    </section>

    <section class="panel">
      <div class="section-head">
        <div><h2>Список банкоматов</h2><p class="muted">Реестр оборудования и технического состояния</p></div>
        <div class="section-actions">
          <label v-if="isAdmin" class="check"><input v-model="includeDeleted" type="checkbox" @change="load"/> Показать удалённые</label>
          <button v-if="isAdmin" class="primary" @click="showForm = true">Добавить банкомат</button>
          <button class="secondary" @click="load">Обновить</button>
        </div>
      </div>
      <p v-if="loading">Загрузка…</p>
      <div v-else class="table-scroll">
        <table>
          <thead><tr><th>Номер</th><th>Модель</th><th>Адрес</th><th>Статус</th><th>Последнее ТО</th><th>Следующее ТО</th><th>Действия</th></tr></thead>
          <tbody>
            <tr v-for="atm in items" :key="atm.id" :class="{ deleted: atm.deletedAt }">
              <td><b>{{ atm.number }}</b></td>
              <td>{{ atm.model }}</td>
              <td>{{ atm.address }}</td>
              <td>
                <select v-if="!isAdmin && !atm.deletedAt" :value="atm.status" @change="setStatus(atm, $event)">
                  <option value="Operational">Работает</option><option value="NeedsMaintenance">Требует ТО</option><option value="UnderRepair">На ремонте</option><option value="OutOfService">Неисправен</option>
                </select>
                <span v-else>{{ ({ Operational: 'Работает', NeedsMaintenance: 'Требует ТО', UnderRepair: 'На ремонте', OutOfService: 'Неисправен' })[atm.status] || atm.status }}</span>
              </td>
              <td>{{ date(atm.lastMaintenanceDate) }}</td>
              <td>{{ date(atm.nextMaintenanceDate) }}</td>
              <td>
                <div class="section-actions">
                  <button v-if="isAdmin && !atm.deletedAt" class="secondary small" @click="openEdit(atm)">Редактировать</button>
                  <button v-if="isAdmin && !atm.deletedAt" class="danger small" @click="remove(atm)">Удалить</button>
                  <button v-if="isAdmin && atm.deletedAt" class="secondary small" @click="restore(atm)">Восстановить</button>
                  <span v-if="atm.deletedAt" class="muted">Удалён</span>
                </div>
              </td>
            </tr>
            <tr v-if="!items.length"><td colspan="7" class="empty">Банкоматы не найдены</td></tr>
          </tbody>
        </table>
      </div>
    </section>

    <div v-if="showForm" class="modal-backdrop" @click.self="showForm = false">
      <section class="panel modal-card">
        <div class="section-head"><h2>Добавить банкомат</h2><button class="secondary small" @click="showForm = false">Закрыть</button></div>
        <form class="form-grid" @submit.prevent="create">
          <label>Номер<input v-model.trim="form.number" required placeholder="ATM-004"/></label>
          <label>Модель<input v-model.trim="form.model" required/></label>
          <label class="wide">Адрес в Казани<input v-model.trim="form.address" required maxlength="255" placeholder="Улица Баумана, дом 10"/><small class="muted">Координаты будут определены автоматически по адресу.</small></label>
          <label>Интервал ТО, дней<input v-model.number="form.maintenanceIntervalDays" type="number" min="1" max="3650" required/></label>
          <p class="muted wide">Участок обслуживания назначается автоматически. Нормативное время ремонта выбирается при создании заявки.</p>
          <div class="wide modal-actions"><button type="button" class="secondary" @click="showForm = false">Отмена</button><button class="primary" :disabled="saving">{{ saving ? 'Определяем адрес…' : 'Добавить банкомат' }}</button></div>
        </form>
      </section>
    </div>

    <div v-if="showEditForm" class="modal-backdrop" @click.self="showEditForm = false">
      <section class="panel modal-card">
        <div class="section-head"><h2>Редактировать банкомат</h2><button class="secondary small" @click="showEditForm = false">Закрыть</button></div>
        <form class="form-grid" @submit.prevent="saveEdit">
          <label>Номер<input v-model.trim="editForm.number" required maxlength="50"/></label>
          <label>Модель<input v-model.trim="editForm.model" required maxlength="100"/></label>
          <label class="wide">Адрес в Казани<input v-model.trim="editForm.address" required maxlength="255"/><small class="muted">Если адрес изменён, координаты будут определены повторно.</small></label>
          <label>Интервал ТО, дней<input v-model.number="editForm.maintenanceIntervalDays" type="number" min="1" max="3650" required/></label>
          <p class="muted wide">Технический статус изменяет инженер. Здесь редактируются регистрационные данные и интервал ТО.</p>
          <div class="wide modal-actions"><button type="button" class="secondary" @click="showEditForm = false">Отмена</button><button class="primary" :disabled="editing">{{ editing ? 'Сохраняем…' : 'Сохранить изменения' }}</button></div>
        </form>
      </section>
    </div>
  </main>
</template>
