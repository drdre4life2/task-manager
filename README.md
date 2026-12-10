# Task Management

ASP.NET Core API, SQL Server, and a Next.js App Router frontend.

## Prerequisites

Install the .NET 10 SDK, Node.js 22 or 24 LTS with npm, and Docker Desktop in Linux-container mode. Docker runs SQL Server for local setup and the integration tests. If you already have SQL Server, use its connection string and skip the Docker startup commands.

All commands below run in PowerShell from the repository root, the folder containing `TaskManagement.sln`.

## 1. Start SQL Server and configure the API

Start Docker Desktop first. These commands create a loopback-only SQL Server instance and a named volume so its data survives restarts.

```powershell
$env:MSSQL_SA_PASSWORD = 'SqlDev!' + [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
docker run -d --name taskmanagement-sql -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD -p 127.0.0.1:1433:1433 -v taskmanagement-sql:/var/opt/mssql mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04

$connection = "Server=127.0.0.1,1433;Database=TaskManagement;User ID=sa;Password=$env:MSSQL_SA_PASSWORD;Encrypt=True;TrustServerCertificate=True"
$jwtKey = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
dotnet user-secrets set --project src/TaskManagement.Api 'ConnectionStrings:DefaultConnection' $connection
dotnet user-secrets set --project src/TaskManagement.Api 'Jwt:SigningKey' $jwtKey
Remove-Item Env:MSSQL_SA_PASSWORD
Remove-Variable connection,jwtKey
```

Wait for `docker logs taskmanagement-sql` to report that SQL Server is ready for client connections. On later sessions use `docker start taskmanagement-sql` to reuse the existing instance. If port 1433 is already taken, choose a different host port in both the Docker bind and connection string. For an existing SQL Server instance, set `ConnectionStrings:DefaultConnection` to its connection string and generate the JWT key separately.

The [API configuration example](src/TaskManagement.Api/appsettings.example.json) lists the settings. The defaults use issuer `TaskManagement.Api`, audience `TaskManagement.Web`, a 15-minute access token, and a 7-day refresh token. Use .NET User Secrets for local secrets and a deployment secret store or environment variables in production. The signing key must be at least 32 bytes.

## 2. Restore dependencies and apply migrations

```powershell
dotnet tool restore
dotnet restore TaskManagement.sln
dotnet ef database update --project src/TaskManagement.Infrastructure --startup-project src/TaskManagement.Api -- --environment Development
npm.cmd --prefix web ci
Copy-Item web/.env.example web/.env.local
```

Re-run the same EF update command after pulling a new migration. The frontend environment file points to `https://localhost:7076`. Keep the configuration examples in Git and the populated local files and secrets out of it.

## 3. Start the API and frontend

Trust the ASP.NET Core development certificate once with `dotnet dev-certs https --trust`. Run these commands in separate PowerShell terminals from the repository root:

```powershell
dotnet run --project src/TaskManagement.Api --launch-profile https
```

```powershell
npm.cmd --prefix web run dev -- --hostname localhost --experimental-https
```

- Frontend: [https://localhost:3000](https://localhost:3000)
- API: [https://localhost:7076](https://localhost:7076)
- API health: [https://localhost:7076/health](https://localhost:7076/health)
- Swagger/OpenAPI: [https://localhost:7076/openapi/v1.json](https://localhost:7076/openapi/v1.json) in Development. This is the OpenAPI document. The project does not host an interactive Swagger UI.

Use HTTPS on both origins so the browser can send the Strict Secure cookie between the localhost ports. Next.js can generate its own localhost certificate for development. In production, serve both behind one HTTPS origin with `/api` routed to the backend, or use same-site HTTPS origins. Set `Frontend__Origin` to the exact frontend origin for credentialed CORS and `NEXT_PUBLIC_API_URL` to the browser-facing API origin before building the frontend.

## Run checks

Run the following from the repository root after restoring dependencies. Backend integration tests require Docker and migrate their own disposable SQL Server instances. They do not use the development database.

```powershell
dotnet test TaskManagement.sln -m:1
npm.cmd --prefix web test
npm.cmd --prefix web run lint
& .\web\node_modules\.bin\tsc.cmd --noEmit --project web/tsconfig.json
npm.cmd --prefix web run build
```

## Architecture and trade-offs

- **Dependencies.** Domain holds entities and validation without ASP.NET or EF. Application depends on Domain and defines use cases and persistence interfaces. Infrastructure implements those interfaces with EF Core and SQL Server. The API composes the layers, validates bearer tokens, and exposes problem responses. Next.js consumes the JSON contracts through one Axios client.
- **Ownership.** The API validates the bearer signature, issuer, audience, expiry, and GUID subject. The stores scope task queries and mutations to that ID. An inaccessible task and a missing task return the same 404 problem. Extra `userId` input is ignored. Duplicate normalized emails return a conflict enforced by a SQL unique index, including concurrent registration.
- **Sessions.** Passwords use ASP.NET Core's password hasher. The browser keeps access tokens in memory. The raw refresh secret lives in a host-only HttpOnly, Secure, SameSite=Strict cookie scoped to `/api/auth`. SQL Server keeps only its SHA-256 hash and the expiry, revocation, and replacement linkage. Rotation inserts the replacement and conditionally revokes the still-active original in one transaction. A losing request rolls back its replacement. Replay rejects the old token without revoking the winner. The client shares one refresh among concurrent 401s and orders logout after pending cookie mutations.
- **Task edits.** SQL Server generates the eight-byte row version, serialized as Base64. PUT uses the version originally read by the client in EF's update predicate. A stale version returns 409. The editor keeps the draft and lets the user explicitly load and review the latest values before another save.
- **SQL queries and indexes.** The list counts the filtered owner query, then projects and pages the requested fields with a deterministic ID tie-breaker. SQL capture verified a filtered `COUNT(*)` and an `ORDER BY … OFFSET … FETCH NEXT` query, with the owner, title, status, and priority predicates applied in SQL. The dashboard performs one owner-scoped aggregate query using a single captured UTC instant. The `(UserId, DueDateUtc)` and `(UserId, Status, DueDateUtc)` indexes support owner-scoped deadline and status queries. Email and refresh hash use unique indexes. Due date ascending is the default sort. Page size defaults to 10 and is capped at 100. Title search is a case-insensitive substring and treats `%`, `_`, and `[` literally.
- **Dates.** The API stores UTC instants. The frontend converts `datetime-local` values from the browser's time zone to ISO UTC and builds edit values from local date components. An unchanged edit preserves the original instant. The tests cover a Lagos time that falls on the previous UTC date.
- **Production scale.** Add authentication rate limits, signing-key rotation or a managed identity provider, and expiry-based refresh-token cleanup. Measure SQL plans with realistic data before adding indexes for priority or creation order. Leading-wildcard title search and deep offset pages may warrant a different search strategy and keyset pagination at scale. Use a least-privileged SQL account and production TLS rather than the local SA and certificate settings.
