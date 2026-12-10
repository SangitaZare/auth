# Auth: JWT login, rotating refresh tokens and role-based permissions

[![CI](https://github.com/SangitaZare/auth/actions/workflows/ci.yml/badge.svg)](https://github.com/SangitaZare/auth/actions/workflows/ci.yml)

**TaskNest** is a small task-board app built around a real authentication and authorization layer: **ASP.NET Core (.NET 10) Web API + Angular 21**. Roles grant *permissions*, permissions gate both the API endpoints and the navigation menu, and the menu a user sees is built from data rather than hard-coded in the client. Longer design notes: [docs/user-authentication-api.md](docs/user-authentication-api.md).

| Admin: every permission | Plain user: fewer menu items |
|---|---|
| ![Admin dashboard](docs/screenshots/admin-dashboard.png) | ![User dashboard](docs/screenshots/user-menu.png) |

![Roles and permissions screen](docs/screenshots/roles-permissions.png)

![Kanban board](docs/screenshots/board.png)

## What it does

- **Register and sign in.** Passwords are hashed with BCrypt; new sign-ups get the `User` role.
- **Short-lived access token + rotating refresh token.** The JWT lasts 15 minutes and carries the user's roles and permission codes. The refresh token lasts 7 days, is stored in the database only as a SHA-256 hash, and is replaced every time it is used.
- **Reuse detection.** Presenting an already-used refresh token revokes all of that user's active refresh tokens.
- **Account lockout.** 5 wrong passwords in a row locks the account for 15 minutes. Wrong email and wrong password return the same message.
- **Permission-based authorization.** Endpoints are marked `[HasPermission("tasks.view")]` and a custom policy provider builds the policy on demand. A fallback policy makes every endpoint require sign-in unless it is explicitly `[AllowAnonymous]`.
- **Data-driven menu.** `GET /api/menu` returns only the items the caller's permissions allow. Route guards in Angular use the same permission codes, and the API enforces them again server-side.
- **Roles and permissions screen.** Admins create roles and tick permissions; the change applies to a user's next token refresh.
- **Admin safety guards.** An admin cannot remove their own Admin role or deactivate their own account, and the Admin role's permissions cannot be edited.
- **The app around it.** Projects with members, a Kanban board (tasks, comments, assignment, filters), a dashboard and a reports page, so the permissions guard real features.

### Seeded roles (10 permissions)

| Role | Permissions | Can |
|---|---|---|
| Admin | 10 | everything, including `roles.manage` and `users.manage` |
| Manager | 7 | tasks, reports, and listing users |
| User | 3 | `profile.view`, `tasks.view`, `tasks.create` |

## Stack

| Layer | Tech |
|---|---|
| API | ASP.NET Core Web API (.NET 10), JWT bearer auth, BCrypt.Net, EF Core with SQLite and migrations, Swagger |
| Frontend | Angular 21 (standalone components, signals), TypeScript, Vitest |

## Run it locally

```bash
# 1. API. Creates and seeds auth.db on first start
cd backend
dotnet run --launch-profile https      # https://localhost:7049 (Swagger UI at /swagger)

# 2. Frontend. Needs Node 22 or 24 (see Tests below)
cd frontend
npm install
npm start                              # http://localhost:4200
```

The frontend's `apiUrl` is set in `frontend/src/environments/environment.ts`. It is `https://localhost:44389` (the IIS Express profile's HTTPS port). If you use `dotnet run --launch-profile https` instead, change it to `https://localhost:7049`.

**Development sign-ins** (only seeded in the Development environment, from `appsettings.Development.json`):

| Email | Password | Role |
|---|---|---|
| admin@example.com | Admin@12345 | Admin |
| priya@example.com | Pass@12345 | Manager |
| sam@example.com | Pass@12345 | User |

Outside Development the API refuses to start while `Jwt:Key` or `Seed:AdminPassword` still holds the `CHANGE-ME` placeholder, and it requires `Cors:AllowedOrigins`. Set them with user-secrets or environment variables (`Jwt__Key`, `Seed__AdminPassword`, `Cors__AllowedOrigins__0`).

## Tests

```bash
cd backend && dotnet test                       # 27 API integration tests
cd frontend && npm test -- --watch=false     # 33 unit tests
```

**Backend (27 xUnit tests).** They start the real API against a throwaway SQLite database, with the migrations and seed data, and call it over HTTP. They cover registration rules, identical login errors for unknown email and wrong password, lockout after 5 failures, refresh-token rotation, reuse detection revoking all of a user's tokens, logout, deactivation, deny-by-default (401), 403 versus 200 by permission, the pruned menu, the admin safety guards, the "role change applies after the next refresh" behaviour, and the startup refusal to run with the placeholder key outside Development.

**Frontend (33 Vitest tests).** They cover the auth service, the HTTP interceptor (including single-flight refresh), route guards, the login page and the dashboard. On Node 25 or newer, set `NODE_OPTIONS=--no-webstorage` first: Node's built-in `localStorage` clashes with the test environment.

## Known limitations

- **Permission changes are not instant.** Permissions live inside the access token, so a revoked permission can stay valid until that token expires (up to 15 minutes) or the client refreshes.
- **Tokens are kept in `localStorage`** by the Angular app so a session survives a page reload. An httpOnly cookie would resist XSS better.
- **No rate limiting** beyond per-account lockout, and no email flow (password reset, confirmation).
- **SQLite** keeps the demo to a single file; a production deployment would use a server database.

## Repository layout

```
backend/    ASP.NET Core Web API: Controllers, Security (permission policy), Services, Data + EF migrations
  tests/AuthApi.Tests   xUnit integration tests that run the real API
frontend/   Angular app: core (auth service, interceptor, guards), layout/shell, pages
docs/       design notes and screenshots
```
