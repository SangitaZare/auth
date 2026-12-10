# Auth (TaskNest): design notes

These notes describe what the code in this repository does today. For setup and screenshots see the [README](../README.md).

## 1. One-line description

An ASP.NET Core (.NET 10) Web API with an Angular 21 front end that handles registration, login, role-based menu access and permission assignment. It uses JWT access tokens with rotating refresh tokens, and a permission model where the navigation menu is driven by data rather than hard-coded.

## 2. Tech stack

- **Backend:** .NET 10 Web API, EF Core 10 with SQLite and migrations, BCrypt.Net for password hashing
- **Auth:** JWT bearer tokens, refresh-token rotation with reuse detection
- **Frontend:** Angular 21 with standalone components and signals
- **Docs and testing:** Swagger (Swashbuckle) in Development, xUnit integration tests for the API, Vitest for the frontend

## 3. Architecture

- **Controllers** (`backend/Controllers`) hold the endpoint logic: `AuthController`, `UsersController`, `RolesController`, `PermissionsController`, `MenuController`, plus projects, tasks, comments and reports.
- **Security** (`backend/Security`) holds the `[HasPermission]` attribute, `PermissionPolicyProvider` and `PermissionHandler`.
- **Services** (`backend/Services`): `TokenService` (issues JWTs and hashes refresh tokens) and `RefreshTokenCleanupService` (background cleanup).
- **Data** (`backend/Data`): one `AppDbContext`, EF migrations, and `DbSeeder`.

## 4. Database design

```
Users ──< UserRoles >── Roles ──< RolePermissions >── Permissions
MenuItems (RequiredPermission = a permission name, or null)
RefreshTokens ──> Users
Projects, ProjectMembers, Tasks, Comments (the app the permissions protect)
```

- `Permissions` rows are string codes such as `tasks.view`. Adding a permission is a row, not a schema change.
- `RolePermissions` attaches permissions to **roles**, never directly to users.
- `MenuItems` stores each item's route and the permission it requires.
- `RefreshTokens` stores the SHA-256 **hash** of each token, never the token.
- Seeded data: 3 roles (Admin 10 permissions, Manager 7, User 3), 10 permissions, 5 menu items.

## 5. The authentication flow

1. The client posts email and password to `/api/auth/login`.
2. The server checks the BCrypt hash. Unknown email and wrong password return the same message. 5 consecutive failures lock the account for 15 minutes.
3. The server loads the user's roles and flattens them into a distinct set of permission names.
4. It issues two tokens:
   - an **access token**, a signed JWT valid for 15 minutes with `sub`, `email`, `role` and `permission` claims;
   - a **refresh token**, a random opaque string valid for 7 days, stored only as a SHA-256 hash.
5. Both are returned in the response body. Every later API call sends `Authorization: Bearer <jwt>`.
6. `/api/auth/refresh` exchanges a valid refresh token for a new pair and marks the old token revoked (**rotation**). The new access token reflects the user's *current* roles and permissions.
7. If a token that was already revoked is presented again, every active refresh token of that user is revoked (**reuse detection**).
8. `/api/auth/logout` revokes the presented refresh token.

Token lifetimes, issuer and audience come from the `Jwt` section of `appsettings.json`. `ClockSkew` is zero, so a 15-minute token really lasts 15 minutes.

## 6. The authorization model

Endpoints check **permissions**, not role names. Roles only grant permissions.

- `[HasPermission("users.manage")]` marks an endpoint.
- `PermissionPolicyProvider` builds the policy for each permission name on demand, so policies are not registered one by one.
- `PermissionHandler` succeeds when the token carries a matching `permission` claim, so the request path needs no database lookup for the check.
- **Deny by default:** a fallback policy requires an authenticated user, so an endpoint with no attribute is closed. Register, login, refresh and logout are explicitly `[AllowAnonymous]`.

## 7. Role-based menu

`GET /api/menu` loads the menu items and returns only those whose required permission the caller holds (items with no required permission are always returned). Angular renders what arrives. The menu is a navigation hint, not access control: every API route has its own server-side permission check, and Angular route guards use the same permission codes.

## 8. Permission assignment and its trade-off

`PUT /api/roles/{id}/permissions` replaces a role's permission set. It rejects unknown permission ids and requires `roles.manage`. The Admin role cannot be edited, so nobody can lock themselves out.

**The trade-off:** permissions are copied into the JWT when it is issued. After a role's permissions change, a user's existing access token keeps its old claims until it expires (at most 15 minutes) or the client refreshes, because the refresh endpoint rebuilds claims from the database. The roles screen says so. Options considered: accept the short window (what this project does), look permissions up on every request (loses statelessness), or version tokens (for example with a security stamp, which this project does not implement).

## 9. The Angular side

- **Token storage:** the session (tokens and user) is kept in memory and mirrored to `localStorage`, so a reload restores it. The trade-off is that script running on the page could read it.
- **HTTP interceptor:** attaches the bearer token; on a 401 it refreshes once and replays the request.
- **Single-flight refresh:** concurrent 401s share one refresh call. Refresh tokens rotate, so parallel refreshes would present an already-spent token and trigger reuse detection.
- **Route guards:** a permission guard reads the required permission for the route; a guest guard keeps signed-in users off the login page.
- **Dynamic menu:** the shell renders the items returned by `/api/menu`.

## 10. Security measures in the code

- BCrypt password hashing
- Account lockout (5 failures, 15 minutes) and identical login error messages
- Refresh tokens stored hashed, rotated on every use, with reuse detection
- Deny-by-default authorization and permission-based endpoint policies
- Startup refuses to run outside Development with the `CHANGE-ME` signing key or admin password, or without `Cors:AllowedOrigins`
- CORS limited to localhost in Development and to configured origins elsewhere
- HTTPS redirection, and `ClockSkew` set to zero
- A background service deletes refresh tokens that expired more than a day ago (every 6 hours)

## 11. Guards against admin mistakes

An admin cannot remove their own Admin role or deactivate their own account, and the Admin role's permissions cannot be edited.

## 12. Known gaps

- Backend and frontend are covered by tests (27 API integration tests, 33 Vitest tests), but there are no browser end-to-end tests.
- Permission changes take up to 15 minutes to reach a signed-in user (section 8).
- Tokens live in `localStorage`, not an httpOnly cookie.
- No per-IP rate limiting, no HSTS configuration, no email flow (password reset, confirmation).
- Menu items are read-only in the UI.
- SQLite, so a single instance; a production deployment would use a server database.

## 13. If asked "tell me about this project"

> "It's a JWT auth system where permissions are data, not code. Roles grant permission codes, those codes gate both the API endpoints and the navigation menu, and refresh tokens rotate with reuse detection. I also documented the main trade-off: permissions live in the access token, so revocation takes up to 15 minutes to reach a signed-in user."
