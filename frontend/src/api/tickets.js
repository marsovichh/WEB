import { mockGetTickets, mockCreateTicket } from './mockTickets.js'
import { apiFetch, readApiResponse } from '../services/api.js'
const USE_MOCK = import.meta.env.VITE_USE_MOCK === 'true'
export const TEST_FORCE_500 = false
export async function getTickets() {
  if (USE_MOCK) { const result = await mockGetTickets(TEST_FORCE_500); if (!result.ok) throw new Error(`HTTP ${result.status}: ${result.data.message}`); return result.data }
  return readApiResponse(await apiFetch('/tickets'))
}
export async function createTicket(body) {
  if (USE_MOCK) { const result = await mockCreateTicket(body, TEST_FORCE_500); if (!result.ok) throw new Error(`HTTP ${result.status}: ${result.data.message}`); return result.data }
  return readApiResponse(await apiFetch('/tickets', { method: 'POST', body: JSON.stringify(body) }))
}
export async function assignTicket(id, assigneeUserId) { return readApiResponse(await apiFetch(`/tickets/${id}/assignee`, { method: 'PATCH', body: JSON.stringify({ assigneeUserId }) })) }
export async function changeTicketStatus(id, status) { return readApiResponse(await apiFetch(`/tickets/${id}/status`, { method: 'PATCH', body: JSON.stringify({ status }) })) }
