const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL || '').replace(/\/+$/, '')
const API_ROOT = `${API_BASE_URL}/api`
export async function apiFetch(path, options = {}) {
  const token = localStorage.getItem('authToken')
  const headers = { ...(options.headers || {}) }
  if (token) headers.Authorization = `Bearer ${token}`
  if (options.body && !(options.body instanceof FormData) && !headers['Content-Type']) headers['Content-Type'] = 'application/json'
  const response = await fetch(path.startsWith('http') ? path : `${API_ROOT}${path}`, { ...options, headers })
  if (response.status === 401 && !path.includes('/auth/login')) {
    localStorage.removeItem('authToken'); localStorage.removeItem('authUser')
    if (window.location.pathname !== '/login') window.location.href = '/login'
  }
  return response
}
export async function readApiResponse(response) {
  if (response.status === 204) return null
  const text = await response.text(); let data = null
  try { data = text ? JSON.parse(text) : null } catch { data = text }
  if (!response.ok) throw new Error(data?.detail || data?.message || data?.title || data?.error || `HTTP ${response.status}`)
  return data
}
export async function apiGet(path) { return readApiResponse(await apiFetch(path)) }
export async function apiPost(path, body) { return readApiResponse(await apiFetch(path, { method: 'POST', body: JSON.stringify(body) })) }
export async function apiPatch(path, body) { return readApiResponse(await apiFetch(path, { method: 'PATCH', body: JSON.stringify(body) })) }
export async function apiDelete(path) { return readApiResponse(await apiFetch(path, { method: 'DELETE' })) }
export function getCurrentUser() { try { return JSON.parse(localStorage.getItem('authUser') || 'null') } catch { return null } }
export function isAuthenticated() { return Boolean(localStorage.getItem('authToken') && getCurrentUser()) }
export function hasRole(role) { return getCurrentUser()?.role === role }
export function logout() { localStorage.removeItem('authToken'); localStorage.removeItem('authUser'); window.location.href = '/login' }
