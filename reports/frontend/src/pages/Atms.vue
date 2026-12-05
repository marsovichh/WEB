<script setup>
import { computed, onMounted, onBeforeUnmount, ref, nextTick } from 'vue'
import { apiGet, apiPost, apiDelete, apiPatch, getCurrentUser } from '../services/api.js'
import { getTickets } from '../api/tickets.js'

const user = getCurrentUser(); const isAdmin = user?.role === 'Admin'
const items = ref([]); const tickets = ref([]); const zones = ref([]); const includeDeleted = ref(false)
const loading = ref(false); const saving = ref(false); const error = ref(''); const message = ref('')
const showForm = ref(false)
const form = ref({ number:'', model:'', address:'', zoneId:'', maintenanceIntervalDays:30 })
let map = null; let markers = []; let L = null
const activeItems = computed(() => items.value.filter(x => !x.deletedAt))
const stats = computed(() => ({
  total: activeItems.value.length,
  operational: activeItems.value.filter(x => x.status === 'Operational').length,
  attention: activeItems.value.filter(x => ['NeedsMaintenance','UnderRepair'].includes(x.status)).length,
  out: activeItems.value.filter(x => x.status === 'OutOfService').length,
  overdue: activeItems.value.filter(x => x.nextMaintenanceDate && new Date(x.nextMaintenanceDate) < new Date()).length,
  completedTickets: tickets.value.filter(t => t.status === 'Closed').length,
  activeTickets: tickets.value.filter(t => ['New','InProgress'].includes(t.status)).length
}))

async function geocode(address) {
  const url = `https://nominatim.openstreetmap.org/search?format=jsonv2&limit=1&countrycodes=ru&q=${encodeURIComponent(address + ', Казань, Россия')}`
  const response = await fetch(url, { headers: { 'Accept-Language': 'ru' } })
  if (!response.ok) throw new Error('Не удалось определить координаты по адресу. Проверьте подключение и адрес.')
  const result = await response.json()
  if (!result.length) throw new Error('Адрес не найден на карте. Уточните улицу и номер дома.')
  return { latitude: Number(result[0].lat), longitude: Number(result[0].lon), address: result[0].display_name }
}

async function load() {
  loading.value = true
  error.value = ''
  const failures = []

  // Загружаем реестр независимо от заявок: ошибка одного API не должна
  // обнулять статистику и скрывать уже полученные банкоматы.
  const [atmsResult, ticketsResult] = await Promise.allSettled([
    apiGet(`/atms?includeDeleted=${includeDeleted.value}`),
    getTickets()
  ])

  if (atmsResult.status === 'fulfilled') items.value = atmsResult.value
  else failures.push(`Банкоматы: ${atmsResult.reason?.message || 'ошибка загрузки'}`)

  if (ticketsResult.status === 'fulfilled') tickets.value = ticketsResult.value
  else failures.push(`Заявки: ${ticketsResult.reason?.message || 'ошибка загрузки'}`)

  if (isAdmin) {
    try {
      zones.value = (await apiGet('/atms/zones')).filter(z => z.city === 'Казань')
    } catch (e) {
      failures.push(`Участки: ${e.message}`)
    }
  }

  error.value = failures.join('. ')
  await nextTick()
  drawMap()
  loading.value = false
}
async function create() {
  error.value = ''; message.value = ''
  if (!form.value.zoneId) { error.value = 'Выберите участок обслуживания'; return }
  saving.value = true
  try {
    const coords = await geocode(form.value.address.trim())
    await apiPost('/atms', { number:form.value.number.trim(), model:form.value.model.trim(), address:form.value.address.trim(), zoneId:Number(form.value.zoneId), ...coords, maintenanceIntervalDays:Number(form.value.maintenanceIntervalDays) })
    message.value = 'Банкомат добавлен и размещён на карте Казани'; showForm.value = false
    form.value = { number:'', model:'', address:'', zoneId:'', maintenanceIntervalDays:30 }
    await load()
  } catch (e) { error.value = e.message }
  finally { saving.value = false }
}
async function remove(item) { if (!confirm(`Удалить банкомат ${item.number}?`)) return; try { await apiDelete(`/atms/${item.id}`); message.value='Банкомат перемещён в удалённые'; await load() } catch(e) { error.value=e.message } }
async function restore(item) { try { await apiPatch(`/atms/${item.id}/restore`,{}); message.value='Банкомат восстановлен'; await load() } catch(e) { error.value=e.message } }
async function setStatus(item,event) { try { await apiPatch(`/atms/${item.id}/status`,{status:event.target.value}); message.value='Статус обновлён'; await load() } catch(e) { error.value=e.message } }
function date(v) { return v ? new Date(v).toLocaleDateString('ru-RU') : '—' }
function clearMarkers(){ markers.forEach(m=>m.remove()); markers=[] }
function drawMap(){ if (!map || !L) return; clearMarkers(); for(const a of activeItems.value){ if(a.latitude==null||a.longitude==null) continue; const color=({Operational:'#16a34a',NeedsMaintenance:'#d97706',UnderRepair:'#2563eb',OutOfService:'#dc2626'})[a.status]||'#64748b'; markers.push(L.circleMarker([a.latitude,a.longitude],{radius:8,color,fillColor:color,fillOpacity:.9}).addTo(map).bindPopup(`<b>${a.number}</b><br>${a.address}<br>${a.status}`)) } }
onMounted(async()=>{ await load(); L=window.L; if(L){ map=L.map('home-atm-map').setView([55.7961,49.1064],11); L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png',{attribution:'&copy; OpenStreetMap contributors',maxZoom:19}).addTo(map); drawMap() } })
onBeforeUnmount(()=>{ if(map){map.remove();map=null} })
</script>

<template>
<main class="page stack">
  <header class="page-title"><div><h1>Панель управления банкоматами</h1><p>Состояние оборудования и расположение сети в Казани</p></div></header>
  <p v-if="error" class="alert error">{{error}}</p><p v-if="message" class="alert success">{{message}}</p>
  <section class="stats-grid">
    <article class="stat-card"><span>Всего банкоматов</span><strong>{{stats.total}}</strong><small>Активное оборудование</small></article>
    <article class="stat-card green"><span>В работе</span><strong>{{stats.operational}}</strong><small>Работают штатно</small></article>
    <article class="stat-card amber"><span>Требуют внимания</span><strong>{{stats.attention}}</strong><small>ТО или ремонт</small></article>
    <article class="stat-card red"><span>Неисправны</span><strong>{{stats.out}}</strong><small>Выведены из эксплуатации</small></article>
    <article class="stat-card blue"><span>Активные заявки</span><strong>{{stats.activeTickets}}</strong><small>Ожидают или выполняются</small></article>
    <article class="stat-card violet"><span>Заявки выполнены</span><strong>{{stats.completedTickets}}</strong><small>Закрытые заявки</small></article>
    <article class="stat-card violet"><span>Просрочено ТО</span><strong>{{stats.overdue}}</strong><small>Наступила дата обслуживания</small></article>
  </section>
  <section class="panel"><div class="section-head"><div><h2>Карта банкоматов Казани</h2><p class="muted">Маркеры окрашены по техническому состоянию оборудования</p></div><button class="secondary" @click="load">Обновить карту</button></div><div id="home-atm-map" class="map-view"></div><p class="muted map-note">Если банкомат не отображается, проверьте корректность его адреса и геокодирования.</p></section>
  <section class="panel"><div class="section-head"><div><h2>Список банкоматов</h2><p class="muted">Реестр оборудования и технического состояния</p></div><div class="section-actions"><label v-if="isAdmin" class="check"><input v-model="includeDeleted" type="checkbox" @change="load"/> Показать удалённые</label><button v-if="isAdmin" class="primary" @click="showForm=true">Добавить банкомат</button><button class="secondary" @click="load">Обновить</button></div></div>
    <p v-if="loading">Загрузка…</p><div v-else class="table-scroll"><table><thead><tr><th>Номер</th><th>Модель</th><th>Адрес</th><th>Статус</th><th>Последнее ТО</th><th>Следующее ТО</th><th>Действия</th></tr></thead><tbody>
      <tr v-for="a in items" :key="a.id" :class="{deleted:a.deletedAt}"><td><b>{{a.number}}</b></td><td>{{a.model}}</td><td>{{a.address}}</td><td><select v-if="!isAdmin&&!a.deletedAt" :value="a.status" @change="setStatus(a,$event)"><option value="Operational">Работает</option><option value="NeedsMaintenance">Требует ТО</option><option value="UnderRepair">На ремонте</option><option value="OutOfService">Неисправен</option></select><span v-else>{{({Operational:'Работает',NeedsMaintenance:'Требует ТО',UnderRepair:'На ремонте',OutOfService:'Неисправен'})[a.status]||a.status}}</span></td><td>{{date(a.lastMaintenanceDate)}}</td><td>{{date(a.nextMaintenanceDate)}}</td><td><button v-if="isAdmin&&!a.deletedAt" class="danger small" @click="remove(a)">Удалить</button><button v-if="isAdmin&&a.deletedAt" class="secondary small" @click="restore(a)">Восстановить</button><span v-if="a.deletedAt" class="muted">Удалён</span></td></tr>
      <tr v-if="!items.length"><td colspan="7" class="empty">Банкоматы не найдены</td></tr>
    </tbody></table></div>
  </section>
  <div v-if="showForm" class="modal-backdrop" @click.self="showForm=false"><section class="panel modal-card"><div class="section-head"><h2>Добавить банкомат</h2><button class="secondary small" @click="showForm=false">Закрыть</button></div><form class="form-grid" @submit.prevent="create"><label>Номер<input v-model.trim="form.number" required placeholder="ATM-004"/></label><label>Модель<input v-model.trim="form.model" required/></label><label class="wide">Адрес в Казани<input v-model.trim="form.address" required placeholder="Улица Баумана, 10"/><small class="muted">Координаты будут определены автоматически по адресу.</small></label><label>Участок обслуживания<select v-model="form.zoneId" required><option value="" disabled>Выберите участок</option><option v-for="z in zones" :key="z.id" :value="z.id">{{z.name}} — {{z.city}}</option></select></label><label>Интервал ТО, дней<input v-model.number="form.maintenanceIntervalDays" type="number" min="1" required/></label><p class="muted wide">Нормативное время ремонта задаётся при создании заявки в зависимости от выбранной неисправности.</p><div class="wide modal-actions"><button type="button" class="secondary" @click="showForm=false">Отмена</button><button class="primary" :disabled="saving">{{saving?'Определяем адрес…':'Добавить банкомат'}}</button></div></form></section></div>
</main>
</template>
