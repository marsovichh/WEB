<script setup>
import { computed, onMounted, onBeforeUnmount, ref, nextTick } from 'vue'
import { getTickets, createTicket, assignTicket, changeTicketStatus } from '../api/tickets.js'
import { apiGet, getCurrentUser } from '../services/api.js'
const user=getCurrentUser();const isAdmin=user?.role==='Admin'
const items=ref([]);const atms=ref([]);const engineers=ref([]);const loading=ref(false);const saving=ref(false);const error=ref('');const message=ref('');const showCompleted=ref(false);const showForm=ref(false)
const issueTypes=[
 {name:'Сбой программного обеспечения',minutes:30},
 {name:'Проблема связи с процессинговым центром',minutes:40},
 {name:'Неисправность дисплея или клавиатуры',minutes:45},
 {name:'Неисправность картридера',minutes:60},
 {name:'Сбой электропитания',minutes:60},
 {name:'Неисправность диспенсера',minutes:120},
 {name:'Замятие банкнот',minutes:45},
 {name:'Плановое техническое обслуживание',minutes:90}
]
const form=ref({title:'',type:'Repair',atmId:'',faultType:issueTypes[0].name,description:'',dueDate:''})
const repairMinutes=computed(()=>issueTypes.find(x=>x.name===form.value.faultType)?.minutes||30)
const visibleItems=computed(()=>items.value.filter(t=>showCompleted.value||!['Closed','Cancelled'].includes(t.status)))
let map=null;let markers=[];let L=null
const types={Scheduled:'Плановое ТО',Repair:'Ремонт'};const statuses={New:'Новая',InProgress:'В работе',Closed:'Завершена',Cancelled:'Отменена'}
async function load(){
  loading.value=true; error.value=''; const failures=[]
  const [ticketsResult, atmsResult] = await Promise.allSettled([getTickets(), apiGet('/atms')])
  if(ticketsResult.status==='fulfilled') items.value=ticketsResult.value
  else failures.push(`Заявки: ${ticketsResult.reason?.message||'ошибка загрузки'}`)
  if(atmsResult.status==='fulfilled') atms.value=atmsResult.value
  else failures.push(`Банкоматы: ${atmsResult.reason?.message||'ошибка загрузки'}`)
  if(isAdmin){
    try { engineers.value=(await apiGet('/users')).filter(x=>x.role==='Engineer') }
    catch(e){ failures.push(`Инженеры: ${e.message}`) }
  }
  error.value=failures.join('. ')
  await nextTick(); drawMap(); loading.value=false
}
async function create(){error.value='';if(!form.value.atmId){error.value='Выберите банкомат';return}if(form.value.title.trim().length<5||form.value.description.trim().length<10){error.value='Заполните тему и описание';return}saving.value=true;try{await createTicket({title:form.value.title.trim(),type:form.value.type,atmId:Number(form.value.atmId),description:form.value.description.trim(),dueDate:form.value.dueDate||null,faultType:form.value.faultType,repairMinutes:repairMinutes.value});message.value='Заявка создана';showForm.value=false;form.value={title:'',type:'Repair',atmId:'',faultType:issueTypes[0].name,description:'',dueDate:''};await load()}catch(e){error.value=e.message}finally{saving.value=false}}
async function assign(item,event){try{await assignTicket(item.id,Number(event.target.value));message.value='Инженер назначен';await load()}catch(e){error.value=e.message}}
async function status(item,event){try{await changeTicketStatus(item.id,event.target.value);message.value='Статус заявки обновлён';await load()}catch(e){error.value=e.message}}
function drawMap(){if(!map||!L)return;markers.forEach(m=>m.remove());markers=[];const ticketAtmIds=new Set(visibleItems.value.map(t=>t.atmId));for(const a of atms.value){if(!ticketAtmIds.has(a.id)||a.latitude==null||a.longitude==null)continue;const linked=visibleItems.value.filter(t=>t.atmId===a.id);const marker=L.marker([a.latitude,a.longitude]).addTo(map).bindPopup(`<b>${a.number}</b><br>${a.address}<br>Заявок: ${linked.length}`);markers.push(marker)}if(markers.length)map.fitBounds(L.featureGroup(markers).getBounds().pad(.15))}
onMounted(async()=>{await load();L=window.L;if(L){map=L.map('ticket-map').setView([55.7961,49.1064],11);L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png',{attribution:'&copy; OpenStreetMap contributors',maxZoom:19}).addTo(map);drawMap()}})
onBeforeUnmount(()=>{if(map){map.remove();map=null}})
</script>
<template><main class="page stack">
<header class="page-title"><div><h1>Заявки на обслуживание</h1><p>Заявки по банкоматам, назначение инженеров и контроль выполнения</p></div><div class="section-actions"><label class="check"><input v-model="showCompleted" type="checkbox" @change="drawMap"/> Показать выполненные</label><button v-if="isAdmin" class="primary" @click="showForm=true">Добавить заявку</button><button class="secondary" @click="load">Обновить</button></div></header>
<p v-if="error" class="alert error">{{error}}</p><p v-if="message" class="alert success">{{message}}</p>
<section class="panel"><div class="section-head"><div><h2>Карта банкоматов по заявкам</h2><p class="muted">На карте отмечены банкоматы, по которым есть отображаемые заявки</p></div></div><div id="ticket-map" class="map-view"></div></section>
<section class="panel"><div class="section-head"><h2>Список заявок</h2><span class="muted">Показано: {{visibleItems.length}}</span></div><p v-if="loading">Загрузка заявок…</p><div v-else class="table-scroll"><table><thead><tr><th>Номер</th><th>Банкомат</th><th>Адрес</th><th>Работы / неисправность</th><th>Норматив, мин.</th><th>Тип</th><th>Статус</th><th>Срок</th><th>Инженер / действие</th></tr></thead><tbody>
<tr v-for="t in visibleItems" :key="t.id"><td><b>{{t.number}}</b></td><td>#{{t.atmId}}</td><td>{{t.atmAddress}}</td><td>{{t.title}}<small v-if="t.faultType" class="muted block">{{t.faultType}}</small></td><td>{{t.repairMinutes??'—'}}</td><td>{{types[t.type]||t.type}}</td><td><select v-if="!isAdmin" :value="t.status" :disabled="t.assigneeUserId!==user.id" @change="status(t,$event)"><option value="New">Новая</option><option value="InProgress">В работе</option><option value="Closed">Завершена</option><option value="Cancelled">Отменена</option></select><span v-else>{{statuses[t.status]||t.status}}</span></td><td>{{t.dueDate?new Date(t.dueDate).toLocaleDateString('ru-RU'):'—'}}</td><td><select v-if="isAdmin" :value="t.assigneeUserId||''" @change="assign(t,$event)"><option value="" disabled>Назначить</option><option v-for="e in engineers" :key="e.id" :value="e.id">{{e.fullName}}</option></select><span v-else>{{t.assigneeUserId?'Назначена':'Не назначена'}}</span></td></tr>
<tr v-if="!visibleItems.length"><td colspan="9" class="empty">Заявок в выбранном представлении нет</td></tr></tbody></table></div></section>
<div v-if="showForm" class="modal-backdrop" @click.self="showForm=false"><section class="panel modal-card"><div class="section-head"><h2>Создать заявку</h2><button class="secondary small" @click="showForm=false">Закрыть</button></div><form class="form-grid" @submit.prevent="create"><label>Банкомат<select v-model="form.atmId" required><option value="" disabled>Выберите банкомат</option><option v-for="a in atms" :key="a.id" :value="String(a.id)">{{a.number}} — {{a.address}}</option></select></label><label>Тип заявки<select v-model="form.type"><option value="Repair">Ремонт</option><option value="Scheduled">Плановое ТО</option></select></label><label class="wide">Неисправность / вид работ<select v-model="form.faultType"><option v-for="x in issueTypes" :key="x.name" :value="x.name">{{x.name}} — {{x.minutes}} мин.</option></select></label><div class="wide norm-box">Нормативное время выполнения: <b>{{repairMinutes}} минут</b></div><label class="wide">Тема заявки<input v-model.trim="form.title" required minlength="5" maxlength="80" placeholder="Краткое описание проблемы"/></label><label>Срок выполнения<input v-model="form.dueDate" type="datetime-local"/></label><label class="wide">Описание<textarea v-model.trim="form.description" rows="3" required minlength="10" maxlength="500" placeholder="Опишите неисправность или необходимые работы"/></label><div class="wide modal-actions"><button type="button" class="secondary" @click="showForm=false">Отмена</button><button class="primary" :disabled="saving">{{saving?'Создание…':'Создать заявку'}}</button></div></form></section></div>
</main></template>
