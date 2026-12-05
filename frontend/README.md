# Frontend

Vue 3 + Vue Router + Vite frontend for ATM Service.

## Run

```bash
npm ci
npm run dev
```

Open `http://127.0.0.1:5173`. Vite proxies `/api`, `/health` and `/info` to `http://localhost:5000`.

Set `VITE_USE_MOCK=false` in `.env.local` to use the real API. Login uses JWT stored in localStorage. Backend authorization remains authoritative; frontend route guards are only a navigation convenience.

The map uses Leaflet loaded from unpkg CDN and OpenStreetMap tiles, so internet access is required for the map view.
