# API contract (current application)

All business endpoints require `Authorization: Bearer <JWT>` unless marked public. Error responses use RFC 7807 ProblemDetails (`type`, `title`, `status`, `detail`, `instance`).

## Authentication
- `POST /api/auth/login` — public; body `{ "login": "admin", "password": "..." }`; returns JWT and user profile.

## Home / dashboard
- `GET /api/home` (Admin) — aggregate counts for active ATMs, operational/attention/out-of-service equipment, active/completed requests and overdue maintenance.

## Users (Admin)
- `GET /api/users` — list users and engineer statistics.
- `POST /api/users/engineers` — register engineer; body `{ "login", "fullName", "password" }`.
- Existing edit/deactivate/restore endpoints retain request history; active work must be reassigned before engineer deactivation.

## ATMs
- `GET /api/atms?includeDeleted=false` — active ATM list; Admin can set `includeDeleted=true`.
- `GET /api/atms/zones` — service zones.
- `POST /api/atms` (Admin) — create ATM with address, zone, optional coordinates and maintenance interval.
- `DELETE /api/atms/{id}` (Admin) — soft delete.
- `PATCH /api/atms/{id}/restore` (Admin) — restore.
- `PATCH /api/atms/{id}/status` (Engineer) — change technical state.
- `PATCH /api/atms/{id}/location` (Admin) — set or correct geographic coordinates.
- `PATCH /api/atms/{id}/details` (Admin) — edit number, model, address, coordinates and maintenance interval.

## Service requests
- `GET /api/tickets` — Admin receives all requests; Engineer receives only assigned requests.
- `GET /api/tickets/{id}` — Admin can read any request; Engineer only an assigned request.
- `GET /api/tickets/fault-types?type=Repair|Scheduled` (Admin) — active work/fault catalog and standard duration.
- `GET /api/tickets/estimate?faultTypeId={id}` (Admin) — creation time, norm and due date based on working calendar.
- `POST /api/tickets` (Admin) — create request with `type` and `faultTypeId`; server copies catalog norm to historical `repair_minutes` and calculates `due_date`.
- `PATCH /api/tickets/{id}/assignee` (Admin) — assign Engineer.
- `PATCH /api/tickets/{id}/status` (assigned Engineer) — change status. Closing stores completion date and recalculates the ATM's next maintenance date.

## Routes
- `GET /api/routes/engineers` (Admin) — engineers and number of active assigned requests.
- `GET /api/routes/optimize/{engineerId}` — Admin can calculate for any Engineer; Engineer only for own user ID.
- `GET /api/routes/optimize-all` — system-wide service sequence.

## EF Core laboratory endpoints (Admin)
- `GET /api/lab10/atms` — EF Core LINQ projection of active ATMs.
- `GET /api/lab10/request-statistics` — EF Core LINQ grouping of requests by status.

## Health
- `GET /health`
- `GET /health/database`
- `GET /info`
