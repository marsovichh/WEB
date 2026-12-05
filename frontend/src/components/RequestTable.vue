<script setup>
defineProps({ items: { type: Array, required: true } })
const typeLabels={Scheduled:'Плановое ТО',Repair:'Ремонт'}
const statusLabels={New:'Новая',InProgress:'В работе',Closed:'Завершена',Cancelled:'Отменена'}
</script>
<template><div class="table-wrap"><table><thead><tr><th>Номер</th><th>Банкомат</th><th>Адрес</th><th>Тема</th><th>Тип</th><th>Статус</th><th>Срок</th></tr></thead><tbody><tr v-for="item in items" :key="item.id"><td>{{item.number}}</td><td>#{{item.atmId}}</td><td>{{item.atmAddress||'—'}}</td><td>{{item.title}}</td><td>{{typeLabels[item.type]||item.type}}</td><td>{{statusLabels[item.status]||item.status}}</td><td>{{item.dueDate?new Date(item.dueDate).toLocaleDateString('ru-RU'):'—'}}</td></tr><tr v-if="!items.length"><td colspan="7" class="empty">Заявок пока нет</td></tr></tbody></table></div></template>
<style scoped>.table-wrap{overflow:auto;background:white;border:1px solid var(--border);border-radius:12px}table{width:100%;border-collapse:collapse;min-width:700px}th,td{text-align:left;padding:.75rem;border-bottom:1px solid #edf0f5}th{font-size:.75rem;color:var(--muted);background:#f8fafc;text-transform:uppercase}.empty{text-align:center;color:var(--muted)}</style>
