
import { mockGetTickets, mockCreateTicket } from './mockTickets.js'

// По умолчанию используется реальный backend.
// Для включения mock-режима укажи VITE_USE_MOCK=true в .env.local.
const USE_MOCK = import.meta.env.VITE_USE_MOCK === 'true'

// Учебный флаг для имитации ошибки 500 в mock-режиме.
export const TEST_FORCE_500 = false

// Адрес backend
const baseUrl = (
  import.meta.env.VITE_API_BASE_URL || 'http://localhost:5000'
).replace(/\/$/, '')

// Получение сообщения об ошибке от сервера
async function readError(response) {
  let message = `HTTP ${response.status}`

  try {
    const data = await response.json()

    message =
      data.message ||
      data.title ||
      data.error ||
      (
        data.errors
          ? Object.values(data.errors).flat().join('; ')
          : ''
      ) ||
      message
  } catch {
    // Ответ может быть пустым или не содержать JSON.
  }

  return new Error(message)
}

// Получение списка заявок
export async function getTickets() {
  if (USE_MOCK) {
    const result = await mockGetTickets(TEST_FORCE_500)

    if (!result.ok) {
      throw new Error(
        `HTTP ${result.status}: ${result.data.message}`
      )
    }

    return result.data
  }

  const response = await fetch(`${baseUrl}/api/tickets`)

  if (!response.ok) {
    throw await readError(response)
  }

  return await response.json()
}

// Создание новой заявки
export async function createTicket(body) {
  if (USE_MOCK) {
    const result = await mockCreateTicket(
      body,
      TEST_FORCE_500
    )

    if (!result.ok) {
      throw new Error(
        `HTTP ${result.status}: ${result.data.message}`
      )
    }

    return result.data
  }

  const response = await fetch(`${baseUrl}/api/tickets`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json'
    },
    body: JSON.stringify(body)
  })

  if (!response.ok) {
    throw await readError(response)
  }

  return await response.json()
}
