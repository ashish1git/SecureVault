# SecureVault

A small **Privileged Access Management (PAM)** system built with C#, ASP.NET Core, SQL Server and Windows technologies (Worker Service, WinForms). It is a learning project inspired by what PAM products do. It is not a production product.

## What is PAM, and why does it matter?

Privileged accounts (database `sa`, root, domain admin) can do anything, so they are the favorite target of attackers. A PAM system keeps these passwords in a **vault** and controls who may use them:

- nobody keeps shared admin passwords in chat or spreadsheets;
- a person must **ask for access** with a reason, and a **different person approves** it;
- the access is **time-limited** and expires by itself;
- every sensitive action leaves an **audit trail**.

SecureVault implements this core loop: *request -> approve -> reveal -> expire -> audit*.

## Architecture

```mermaid
flowchart LR
    subgraph Clients
        WF["WinForms client"]
        SW["Swagger UI / any HTTP client"]
    end
    WF -- "HTTP + JWT" --> API
    SW -- "HTTP + JWT" --> API
    subgraph Server
        API["SecureVault.Api<br/>ASP.NET Core Web API"]
        WK["SecureVault.Worker<br/>Worker Service / Windows Service"]
        CORE["SecureVault.Core<br/>entities, DbContext, AES-GCM, audit actions"]
    end
    API --- CORE
    WK --- CORE
    API -- "EF Core" --> DB[("SQL Server")]
    WK -- "EF Core: expire requests + audit" --> DB
```

| Project | Role |
|---|---|
| `src/SecureVault.Core` | Entities, enums, `SecureVaultDbContext`, EF migrations, `AesGcmCryptoService`, audit action names |
| `src/SecureVault.Api` | REST API: auth (JWT), credential vault, access-request workflow, audit, global error handling |
| `src/SecureVault.Worker` | Background service that marks expired approvals as `Expired` and audits it. Runs as a console app or a Windows Service |
| `src/SecureVault.WinForms` | Windows desktop client for the API |
| `tests/SecureVault.Tests` | xUnit tests (unit and integration) |

## Features

- **Login** with BCrypt-hashed passwords and a signed **JWT** (60 minutes).
- **Role-based access control**: `Admin`, `Approver`, `User`.
- **Vault**: credentials are stored encrypted with **AES-256-GCM**. The API never returns a password in lists.
- **Access requests**: a user asks for a credential with a reason and a duration (5-480 minutes). An approver or admin approves or rejects it. Nobody can decide their own request.
- **Reveal**: the password is returned only to an Admin, or to a user with an **approved, unexpired** request for that credential.
- **Audit log**: logins (success and failure), credential changes, request decisions and **every reveal (allowed and denied)**, with the caller's IP. Admin-only endpoint with paging and filters.
- **Worker**: every 60 seconds, approved requests past their time are set to `Expired` and an `AccessExpired` audit row is written.
- **WinForms client**: login, vault grid, request access, reveal (shown for 10 seconds), approvals tab for approvers.
- Consistent **ProblemDetails** JSON errors.

## Screenshots

Captured from the running application (local Development setup, demo data).

**Swagger UI**: every endpoint, with the Authorize button for the JWT.

<img src="screenshots/swagger.png" alt="Swagger UI listing the SecureVault endpoints" width="700">

**WinForms client**: after approval, Reveal shows the password and the dialog closes itself after 10 seconds.

<img src="screenshots/winforms-reveal.png" alt="WinForms reveal dialog with a 10 second countdown" width="420">

**Audit log**: `GET /api/audit` as admin. The newest entries show the approval and the reveal, with user, details and IP.

<img src="screenshots/audit-log.png" alt="Audit log response in Swagger showing RevealAllowed and RequestApproved entries" width="700">

## Tech stack

C# on **.NET 11** (SDK 11.0.100), ASP.NET Core Web API, Entity Framework Core 11 + SQL Server 2022, JWT Bearer authentication, BCrypt.Net-Next, Swashbuckle (Swagger), .NET Worker Service (`UseWindowsService`), Windows Forms, xUnit with `WebApplicationFactory` and EF Core InMemory.

## Prerequisites

- **.NET SDK 11.0.100** (check with `dotnet --version`). The projects target `net11.0` (WinForms: `net11.0-windows`).
- **Windows** to build and run the whole solution, because the WinForms project is Windows-only. The API, Worker and tests are cross-platform code, but this project was only built and tested on Windows 11.
- **Docker Desktop** (for SQL Server), or any SQL Server 2019+ you can reach.
- The EF tool: `dotnet tool install --global dotnet-ef`. **Open a new terminal afterwards**: an already open terminal does not see the tool until its PATH is refreshed (`dotnet ef` would say "command not found").

## Setup

All commands are PowerShell, run from the repository root.

### 1. Start SQL Server

```powershell
docker run -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=<YourStrong!Passw0rd>" -p 1433:1433 --name sqlserver -d mcr.microsoft.com/mssql/server:2022-latest
```

Choose your own password (it must meet SQL Server's complexity rules). Wait about 20-30 seconds until `docker logs sqlserver` shows "ready for client connections".

### 2. Configure secrets (never committed)

Secrets are stored with [.NET user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets), outside the repository. Generate keys first:

```powershell
# 32-byte AES-256 key (base64)
$b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)

# JWT signing key (48 random bytes = 64 characters; the API requires at least 32 characters)
$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)
```

Then store them (replace the placeholders):

```powershell
cd src/SecureVault.Api
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost,1433;Database=SecureVault;User Id=sa;Password=<YourStrong!Passw0rd>;TrustServerCertificate=True"
dotnet user-secrets set "Jwt:Key" "<jwt key from above>"
dotnet user-secrets set "Jwt:Issuer" "SecureVault.Api"
dotnet user-secrets set "Jwt:Audience" "SecureVault.Clients"
dotnet user-secrets set "Crypto:Key" "<aes key from above>"
cd ../SecureVault.Worker
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost,1433;Database=SecureVault;User Id=sa;Password=<YourStrong!Passw0rd>;TrustServerCertificate=True"
cd ../..
```

The API refuses to start if `Jwt:Key` is shorter than 32 characters or `Crypto:Key` is not a valid 32-byte base64 value. **If you change `Crypto:Key` later, credentials already stored cannot be decrypted** (there is no key rotation).

### 3. Build and test

```powershell
dotnet build
dotnet test
```

The tests need no database and no secrets.

### 4. Create the database

In the **Development** environment the API applies migrations and seeds three demo users when it starts, so you can skip this step. To do it by hand:

```powershell
dotnet ef database update --project src/SecureVault.Core --startup-project src/SecureVault.Api
```

Demo users (created **only in Development**; change or remove them for any other use):

| Username | Password | Role |
|---|---|---|
| `admin` | `Admin@123` | Admin |
| `approver` | `Approver@123` | Approver |
| `user` | `User@123` | User |

## Run

```powershell
# API (http://localhost:5130, Swagger at /swagger)
dotnet run --project src/SecureVault.Api --launch-profile http

# Worker, as a console app (use a second terminal; start the API once first so the database exists)
dotnet run --project src/SecureVault.Worker
#   check every 5 s instead of 60 s, handy for demos:
$env:Worker__IntervalSeconds = "5"; dotnet run --project src/SecureVault.Worker

# WinForms client (a third terminal; the API must be running)
dotnet run --project src/SecureVault.WinForms
```

The client reads the API address from `src/SecureVault.WinForms/appsettings.json` (`ApiBaseUrl`, default `http://localhost:5130`). If you run the API's `https` profile instead, set it to `https://localhost:7021` and trust the dev certificate (`dotnet dev-certs https --trust`). Do not use an `http` address that redirects to `https`: the `Authorization` header is dropped on a redirect.

## Demo script

1. **Admin creates a credential.** In Swagger (`http://localhost:5130/swagger`) call `POST /api/auth/login` with `admin` / `Admin@123`, copy the token, click **Authorize**, paste the token. Then `POST /api/credentials` with
   `{"name":"Prod DB root","targetSystem":"db01.corp.local","accountUsername":"sa","password":"S3cr3t-Pa55!"}`.
2. **User requests access.** Start the WinForms client, log in as `user` / `User@123`. In the **Vault** tab click **Reveal** to see it refused ("Access denied"). Click **Request access**, enter a reason and 30 minutes. The **My requests** tab shows it as `Pending`.
3. **Approver approves.** Log out, log in as `approver` / `Approver@123`, open the **Approvals** tab, select the request, **Approve**.
4. **User reveals.** Log in as `user` again and click **Reveal**. The password is shown for 10 seconds and the window closes by itself.
5. **Worker expires it.** The minimum duration is 5 minutes. To see expiry immediately, make the approval already expired and let the worker pick it up (with the worker running):
   ```powershell
   docker exec sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "<YourStrong!Passw0rd>" -C -d SecureVault -Q "UPDATE AccessRequests SET ExpiresAt = DATEADD(minute,-1,SYSUTCDATETIME()) WHERE Status='Approved'"
   ```
   Within one interval the worker logs "Expired 1 access request(s)" and **Reveal** is refused again.
6. **Audit.** As admin, `GET /api/audit` (filters: `userId`, `action`, `page`, `pageSize`) shows every step, including `RevealDenied`, `RevealAllowed` and `AccessExpired`.

## API endpoints

| Method | Path | Who | Purpose |
|---|---|---|---|
| POST | `/api/auth/login` | anyone | Returns a JWT |
| GET | `/api/auth/me` | logged in | Current user's claims |
| GET | `/api/auth/admin-only` | Admin | Role check sample |
| GET | `/api/credentials` | logged in | List metadata (never the password) |
| POST | `/api/credentials` | Admin | Create (password is encrypted) |
| PUT | `/api/credentials/{id}` | Admin | Update (a new password is re-encrypted with a new nonce) |
| DELETE | `/api/credentials/{id}` | Admin | Delete (409 if it has access requests) |
| GET | `/api/credentials/{id}/reveal` | Admin, or user with an approved unexpired request | Decrypted password (audited) |
| POST | `/api/requests` | User, Approver | Request access (reason, 5-480 minutes) |
| GET | `/api/requests/mine` | User, Approver | Own requests |
| GET | `/api/requests/pending` | Approver, Admin | Requests waiting for a decision |
| POST | `/api/requests/{id}/approve` | Approver, Admin | Approve (not your own request) |
| POST | `/api/requests/{id}/reject` | Approver, Admin | Reject (not your own request) |
| GET | `/api/audit` | Admin | Audit log with paging and filters |

## Security decisions

- **Passwords of users: BCrypt.** One-way and deliberately slow. The login error is the same for an unknown user and a wrong password.
- **Vault secrets: AES-256-GCM.** Vault passwords must be given back, so they are encrypted (reversible), not hashed. GCM also detects tampering (authentication tag). Every encryption uses a fresh random 12-byte nonce.
- **JWT** (HMAC-SHA256) with issuer, audience, lifetime and signature validation, 30 s clock skew. Keys come from user-secrets or environment variables, never from the repository.
- **RBAC** with `[Authorize(Roles = ...)]`. For reveal, the role is read from the database on every call, not from the token.
- **Separation of duties.** Nobody can approve or reject their own request, whatever their role.
- **Atomic approve/reject.** One `UPDATE ... WHERE Status = 'Pending'` means that if two approvers click at the same moment, only one wins and the other gets 409.
- **Time-limited access.** Reveal checks `ExpiresAt` directly, so access ends on time even before the worker updates the status.
- **Audit.** Sensitive actions are logged with user, action, entity, details and IP. Audit rows have no foreign key to users, so they survive user deletion. Passwords are never written to the log.
- **No secrets in git.** Connection strings and keys live in user-secrets. Unhandled errors return a generic ProblemDetails (details only in Development).

## Tests

```powershell
dotnet test
dotnet test --filter "FullyQualifiedName~AccessPolicyTests"
```

41 tests: AES-GCM (round trip, tampering, unique nonce, wrong key), access policy (admin, approved, expired, rejected, pending, other user, other credential), expiry worker, WinForms `ApiClient` (fake HTTP handler), and API integration tests with `WebApplicationFactory` (login returns a token, 401 without a token, 403 for the wrong role). The integration tests run the real pipeline against an in-memory database, so they need no SQL Server.

## Known limitations / future improvements

- **No key rotation and no key id.** Changing `Crypto:Key` makes stored credentials unreadable. A real system would version keys and use a KMS or HSM.
- **No associated data (AAD) in AES-GCM.** Binding the credential id as AAD would stop a ciphertext row from being copied to another credential.
- **No rate limiting or account lockout on login.** Failed logins are audited but not throttled.
- **Tests use EF Core InMemory**, which does not enforce foreign keys or translate SQL. SQL behaviour was checked by hand against a real SQL Server, not by automated tests. `AccessRequestService` (self-approval, duplicate request, atomic approve) has no xUnit tests yet.
- **The WinForms UI has no automated tests.** Only `ApiClient` is unit tested. The forms were exercised once through scripted UI automation and screenshots.
- **The Windows Service install (`sc.exe`) was not tested.** The Worker was tested as a console app and as a published executable running in Production mode with the connection string in an environment variable.
- **Run a single Worker instance.** Two instances could both expire the same row and write duplicate audit rows.
- **Pending requests never expire**, and a reject records the decision only in the audit log (the table has no "rejected by" column).
- **HS256 symmetric JWT, no refresh tokens, no token revocation** (a token stays valid until it expires, 60 minutes).
- **Audit is append-only in code only.** Nothing at the database level (permissions) prevents edits.
- **Every logged-in user can list credential names, target systems and account names** (not passwords).
- **Development setup uses the `sa` login** and auto-applies migrations and demo users. A real deployment needs a least-privilege SQL login, migrations as a separate step, and no demo users.
- **The client password is a normal .NET string** in memory until garbage collection.
- `X-Forwarded-For` is deliberately not trusted for the audit IP. Behind a reverse proxy, forwarded-headers handling must be configured.
