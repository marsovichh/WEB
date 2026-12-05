import { ref } from 'vue'
// Legacy in-memory store retained for compatibility with earlier lab components.
export const items = ref([])
export function addItem(item) { const created={id:Date.now(),number:`LOCAL-${Date.now()}`,...item,status:'New'};items.value.push(created);return created }
