# Claims workspace assessment

A local demonstration of a country-scoped insurance claims workflow. An officer creates a claimant; the claimant signs in, changes the temporary password, and submits a claim; an officer reviews and decides it. This is an assessment prototype, not a production deployment.

## Prerequisites

- .NET 10 SDK; Node.js compatible with Angular 22 and npm.
- SQL Server and `sqlcmd`, or another way to execute the SQL script. The script requires permission to create schemas and tables in a new dedicated database.
- Windows PowerShell 7 for the examples below. On this development machine the SDK is also at `$env:LOCALAPPDATA\ChubbAssessment\dotnet\dotnet.exe`.

If `dotnet` is not on the PATH on this development machine, run the following in each PowerShell terminal before the commands below:

```powershell
$env:PATH = "$env:LOCALAPPDATA\ChubbAssessment\dotnet;$env:PATH"
```

## Database and demo accounts

Create a **new, empty** database named `ChubbClaims`, then execute `database/001_initial.sql` against it. The script refuses to overwrite an existing initial schema. On the development machine this has already been done; do not run it again against the existing database.

For a fresh setup, the following uses Windows Authentication. Replace the server if necessary; do not run against an existing database.

```powershell
sqlcmd -S localhost -E -C -b -Q "CREATE DATABASE [ChubbClaims]"
sqlcmd -S localhost -E -C -b -d ChubbClaims -i database/001_initial.sql
```

Create the six development officer accounts once. This prints each randomly generated temporary password **only once**; handle them securely and do not commit them. Each officer is required to change their password on first sign-in.

```powershell
$env:CLAIMS_SETUP_CONNECTION = 'Server=localhost;Database=ChubbClaims;Integrated Security=true;TrustServerCertificate=true'
dotnet run --project backend/Claims.Setup
Remove-Item Env:CLAIMS_SETUP_CONNECTION
```

If an officer named `officer` already exists in a tenant, setup skips it and cannot recover its password. Reset and account recovery are not implemented.

## Run the application

In an API terminal, set a connection string and signing key through environment variables. This example uses Windows Authentication for local development. For a server using SQL authentication, provide its credential through a secret manager or protected environment configuration; never commit it. Use a persistent, high-entropy signing secret on a deployed instance, rotate it securely, and use HTTPS. The `TrustServerCertificate` option below is for local development only.

```powershell
$env:ConnectionStrings__Claims = 'Server=localhost;Database=ChubbClaims;Integrated Security=true;TrustServerCertificate=true'
$env:Jwt__SigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5080'
dotnet run --no-launch-profile --project backend/Claims.Api
```

In a second terminal:

```powershell
cd frontend
npm ci
npm start
```

Open `http://localhost:4200`. Select the country and sign in as its seeded officer. The API's development OpenAPI document is at `http://localhost:5080/openapi/v1.json`. The Angular API URL and CORS origin are currently hard-coded for local development.

## Design and security

- SQL Server has shared identity/tenant tables and separate country schemas. The tenant is taken from a validated token and resolved through the shared database, not a request parameter. Officers are limited to their tenant; claimants are restricted to their own claims.
- Authentication is required by default for mapped endpoints, with explicit exceptions for login, health, and development OpenAPI. Claimant claim responses omit internal actor and assignment identifiers and rowversions; claimant history omits actor identifiers. API responses have `Cache-Control: no-store`.
- Passwords use ASP.NET Core Identity's password hasher. Temporary passwords are random; first-login change is enforced server-side. Tokens are signed, expire in 15 minutes, and are checked against the active user and a version that changes on password change. No refresh tokens are implemented. Sign-out currently clears the browser's in-memory token; it does not revoke a copied token before expiry.
- Login and general API requests have in-process, per-IP rate limits. These are demonstrations, not a distributed defence, and require a trusted proxy strategy in deployment.
- The domain enforces the state transitions and a SQL Server rowversion detects stale edits. Submission uses a per-tenant SQL application lock and a transaction for least-workload assignment; ties use a deterministic officer ID order, not round robin. Assignment changes, review and decisions are audited transactionally.
- The web project (`Claims.Api`) contains HTTP controllers. `Claims.Application` contains contracts, MediatR commands, queries and handlers; `Claims.Domain/Models` contains the claim model; `Claims.Infrastructure` contains SQL Server and local identity implementations. Commands represent changes and queries represent reads. Claim decision and assignment orchestration is in an application handler behind a persistence port. This is still an incremental architecture: other handlers delegate to coarse infrastructure services that contain workflow logic, and the API composition root directly checks token state using EF Core. It is not yet fully clean or independently security-reviewed.
- Tenant-specific required fields are developer-managed in `TenantFields.cs`; Malaysia requires phone number and incident location. Extension answers are validated and stored as JSON. The five other markets currently use only common fields; all use the same workflow.
- The summary is an operational sum of estimated losses on open claims grouped by currency, not an actuarial reserve. Currency validation checks the three-letter shape, not an authoritative ISO currency list; the UI assumes two decimal places.

## Tests and known gaps

Run `dotnet test ChubbClaims.slnx`, `npm test -- --watch=false` in `frontend`, and `npm run build`. `backend/Claims.Tests/integration.ps1` creates a uniquely named SQL Server test database, tests the API, and removes the database in a `finally` block, including when a test fails. It uses Windows Authentication and `localhost`. If cleanup fails, the script reports the database name for manual removal.

Important remaining work includes full CQRS/handler separation; robust migration orchestration across tenant schemas; exhaustive tenant isolation, assignment-concurrency, rate-limit and authorization tests; a production identity provider, HTTPS, secure configuration, account recovery and account-level lockout; deployment and monitoring; and a full accessibility and independent security review. The local login performs dummy hash verification for unknown accounts to reduce one timing signal, but this does not eliminate all timing differences. Schema separation does not by itself provide independent database security: all requests currently use one database connection identity. Validate the supplied assumptions with the business before production.

The assessment brief also describes requesting additional information and possible event-driven processing. Those features, external email, settlement payment, and Kafka are not implemented. REST supports the synchronous operations here; events could later support notifications and reporting when there is a demonstrated need.

See [the planning record](docs/PLANNING.md) and [AI working journal](docs/AI_WORKING_JOURNAL.md) for the decisions and trade-offs.
