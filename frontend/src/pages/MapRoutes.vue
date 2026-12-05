<script setup>
import { onMounted, onBeforeUnmount, ref, watch, nextTick } from 'vue'
import { apiGet } from '../services/api.js'
import { addStreetBasemap, KAZAN_CENTER } from '../services/mapLayers.js'

const user = JSON.parse(localStorage.getItem('authUser') || '{}')
const isAdmin = user.role === 'Admin'
const atms = ref([])
const engineers = ref([])
const engineerId = ref(isAdmin ? '' : String(user.id || ''))
const routeData = ref(null)
const routeMode = ref('')
const error = ref('')
const loading = ref(false)

let map = null
let markers = []
let routeLine = null
let L = null

async function load() {
  error.value = ''
  const results = await Promise.allSettled([
    apiGet('/atms'),
    ...(isAdmin ? [apiGet('/routes/engineers')] : [])
  ])
  if (results[0].status === 'fulfilled') atms.value = results[0].value
  else error.value = `Банкоматы: ${results[0].reason?.message || 'ошибка загрузки'}`
  if (isAdmin && results[1]) {
    if (results[1].status === 'fulfilled') {
      engineers.value = results[1].value
      if (!engineerId.value && engineers.value.length) engineerId.value = String(engineers.value[0].engineerId)
    } else error.value = [error.value, `Инженеры: ${results[1].reason?.message || 'ошибка загрузки'}`].filter(Boolean).join('. ')
  }
}

async function optimizeEngineerRoute() {
  if (!engineerId.value) return
  loading.value = true
  error.value = ''
  routeMode.value = 'engineer'
  try {
    routeData.value = await apiGet(`/routes/optimize/${engineerId.value}`)
    await draw()
  } catch (e) { error.value = e.message || 'Не удалось рассчитать маршрут инженера' }
  finally { loading.value = false }
}

async function optimizeAllAtms() {
  if (!isAdmin) return
  loading.value = true
  error.value = ''
  routeMode.value = 'network'
  try {
    routeData.value = await apiGet('/routes/optimize-all')
    await draw()
  } catch (e) { error.value = e.message || 'Не удалось рассчитать общесетевой маршрут' }
  finally { loading.value = false }
}

function clearLayers() {
  markers.forEach(marker => marker.remove())
  markers = []
  if (routeLine) { routeLine.remove(); routeLine = null }
}

async function draw() {
  await nextTick()
  if (!map || !L) return
  clearLayers()
  for (const atm of atms.value) {
    if (atm.latitude == null || atm.longitude == null) continue
    const color = ({ Operational: '#16a34a', NeedsMaintenance: '#d97706', UnderRepair: '#2563eb', OutOfService: '#dc2626' })[atm.status] || '#64748b'
    const marker = L.circleMarker([atm.latitude, atm.longitude], { radius: 8, color, fillColor: color, fillOpacity: 0.9 })
      .addTo(map).bindPopup(`<b>${escapeHtml(atm.number)}</b><br>${escapeHtml(atm.address)}<br>${escapeHtml(atm.status)}`)
    markers.push(marker)
  }

  const stops = routeData.value?.stops || []
  if (stops.length >= 2) {
    const coordinates = stops.map(stop => [stop.latitude, stop.longitude])
    routeLine = L.polyline(coordinates, { color: routeMode.value === 'network' ? '#7c3aed' : '#2563eb', weight: 5, opacity: 0.85 }).addTo(map)
    map.fitBounds(routeLine.getBounds().pad(0.15))
  } else if (stops.length === 1) {
    map.setView([stops[0].latitude, stops[0].longitude], 14)
  } else if (markers.length) {
    map.fitBounds(L.featureGroup(markers).getBounds().pad(0.15))
  } else {
    map.setView(KAZAN_CENTER, 11)
  }
}

function escapeHtml(value) {
  return String(value ?? '').replace(/[&<>"']/g, char => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[char])
}

onMounted(async () => {
  L = window.L
  if (!L) { error.value = 'Не удалось загрузить библиотеку карты. Проверьте подключение к интернету.'; return }
  map = L.map('atm-map').setView(KAZAN_CENTER, 11)
  addStreetBasemap(map)
  await load()
  await draw()
})

onBeforeUnmount(() => { if (map) { map.remove(); map = null } })
watch(atms, draw)
</script>

<template>
  <main class="page stack">
    <header class="page-title"><div><h1>Карта и маршруты</h1><p>Банкоматы Казани и математическая оптимизация последовательности обслуживания</p></div></header>
    <section class="panel route-controls">
      <label v-if="isAdmin">Инженер
        <select v-model="engineerId">
          <option value="" disabled>Выберите инженера</option>
          <option v-for="engineer in engineers" :key="engineer.engineerId" :value="String(engineer.engineerId)">{{ engineer.fullName }} · активных заявок: {{ engineer.activeTickets }}</option>
        </select>
      </label>
      <div class="section-actions">
        <button class="primary" :disabled="loading || !engineerId" @click="optimizeEngineerRoute">{{ loading && routeMode === 'engineer' ? 'Рассчитываем…' : 'Маршрут инженера' }}</button>
        <button v-if="isAdmin" class="secondary" :disabled="loading" @click="optimizeAllAtms">{{ loading && routeMode === 'network' ? 'Рассчитываем…' : 'Оптимизировать маршрут по сети' }}</button>
      </div>
      <p v-if="error" class="alert error">{{ error }}</p>
    </section>
    <div id="atm-map" class="map-view"></div>
    <section v-if="routeData" class="panel">
      <h2>{{ routeMode === 'network' ? 'Общесетевой маршрут обслуживания' : 'Маршрут инженера' }}</h2>
      <p class="muted">Остановок: {{ routeData.stops.length }} · Расстояние: {{ routeData.totalDistanceKm }} км · Перемещение: {{ routeData.totalTravelMinutes }} мин. · Работы: {{ routeData.totalServiceMinutes }} мин. · Длительность: {{ routeData.totalDurationMinutes }} мин.</p>
      <p class="muted">Целевая функция: {{ routeData.objectiveValue }}; исходная последовательность: {{ routeData.baselineObjectiveValue }}; улучшение: {{ routeData.improvementPercent }}%.</p>
      <p class="muted">{{ routeData.isGloballyOptimal ? 'Найден глобально оптимальный маршрут точным методом.' : 'Найдено улучшенное решение; глобальная оптимальность для такого количества остановок математически не доказана.' }} {{ routeData.optimizationMethod }}.</p>
      <p class="muted">{{ routeData.modelDescription }}</p>
      <p class="muted">{{ routeData.routeStartPolicy }}</p>
      <p class="muted">{{ routeData.distanceModel }}</p>
      <p v-if="routeData.excludedWithoutCoordinates" class="alert">Исключено из последовательности из-за отсутствия координат: {{ routeData.excludedWithoutCoordinates }}. На главной странице можно определить координаты по адресу.</p>
      <div class="table-scroll">
        <table>
          <thead><tr><th>Порядок</th><th>Банкомат</th><th>Заявки / работы</th><th>Содержание работ</th><th>Переезд, мин.</th><th>Работы, мин.</th><th>Завершение от старта, мин.</th><th>Вес приоритета</th></tr></thead>
          <tbody>
            <tr v-for="stop in routeData.stops" :key="stop.atmId">
              <td>{{ stop.sequence }}</td><td>{{ stop.atmNumber }}<br/><span class="muted">{{ stop.address }}</span></td><td>{{ stop.ticketNumbers || 'Плановое ТО' }}</td><td>{{ stop.workDescription || 'Техническое обслуживание' }}</td><td>{{ stop.travelMinutes }}</td><td>{{ stop.repairMinutes }}</td><td>{{ stop.completionMinutes }}</td><td>{{ Number(stop.priorityWeight).toFixed(2) }}</td>
            </tr>
            <tr v-if="!routeData.stops.length"><td colspan="8">Нет активных заявок или наступившего срока планового ТО с координатами.</td></tr>
          </tbody>
        </table>
      </div>
    </section>
  </main>
</template>
