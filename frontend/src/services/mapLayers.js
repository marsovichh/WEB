/**
 * Единая картографическая подложка для всех страниц ATM Service.
 * Используется прежняя стандартная подложка OpenStreetMap.
 * Префикс Leaflet отключён, но атрибуция OpenStreetMap сохранена.
 */
export function addStreetBasemap(map) {
  const L = window.L
  if (!L || !map) return null

  // Убираем стандартную подпись Leaflet (в ней встроен флаг),
  // сохраняя обязательную подпись поставщика картографических данных.
  map.attributionControl?.setPrefix(false)

  return L.tileLayer(
    'https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png',
    {
      maxZoom: 19,
      attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap contributors</a>'
    }
  ).addTo(map)
}

export const KAZAN_CENTER = [55.7961, 49.1064]
