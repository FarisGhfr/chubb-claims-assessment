# Claims workspace assessment

A local demonstration of a country-scoped insurance claims workflow. A tenant admin creates officers and claimants; a claimant signs in, changes the temporary password, and submits a claim; an officer reviews and decides it. This is an assessment prototype, not a production deployment.

## Prerequisites

- .NET 10 SDK; Node.js compatible with Angular 22 and npm.
- SQL Server and `sqlcmd`, or another way to execute the SQL script. The script requires permission to create schemas and tables in a new dedicated database.
- Windows PowerShell 5.1 or PowerShell 7 for the startup examples below. The integration test script requires PowerShell 7. On this development machine the SDK is also at `$env:LOCALAPPDATA\ChubbAssessment\dotnet\dotnet.exe`.

If `dotnet` is not on the PATH on this development machine, run the following in each PowerShell terminal before the commands below:

```powershell
$env:PATH = "$env:LOCALAPPDATA\ChubbAssessment\dotnet;$env:PATH"
```

## Database and demo accounts

Create a **new, empty** database named `ChubbClaims`, then execute `database/001_initial.sql` and `database/003_claim_events.sql` against it. The initial script refuses to overwrite an existing schema. On the development machine both have already been applied; do not rerun the initial script against the existing database. If upgrading a database created by the earlier two-role version, back it up and run `database/002_admin_role.sql` and `database/003_claim_events.sql`. Both upgrades are safe to rerun.

For a fresh setup, the following uses Windows Authentication. Replace the server if necessary; do not run against an existing database.

```powershell
sqlcmd -S localhost -E -C -b -Q "CREATE DATABASE [ChubbClaims]"
sqlcmd -S localhost -E -C -b -d ChubbClaims -i database/001_initial.sql
sqlcmd -S localhost -E -C -b -d ChubbClaims -i database/003_claim_events.sql
```

Create the six development admin accounts once. This prints each randomly generated temporary password **only once**; handle them securely and do not commit them. Each admin is required to change their password on first sign-in. Existing officer accounts are preserved.

```powershell
$env:CLAIMS_SETUP_CONNECTION = 'Server=localhost;Database=ChubbClaims;Integrated Security=true;TrustServerCertificate=true'
dotnet run --project backend/Claims.Setup
Remove-Item Env:CLAIMS_SETUP_CONNECTION
```

If an active admin named `admin` already exists in a tenant, setup skips it and cannot recover its password. An inactive or non-admin account with that username must be resolved before setup. Reset and account recovery are not implemented.

## Start local Kafka

Kafka is used for asynchronous in-app claim-submission notifications. It is **optional for local startup**: if it is disabled or unavailable, claims still submit and their outbox events remain pending for a later retry. Notifications appear once Kafka is enabled and the consumer processes them. This project does not send email.

For this Windows development machine, Apache Kafka 3.9.2 has been extracted under `%LOCALAPPDATA%\ChubbAssessment\kafka_2.13-3.9.2`; the script can use the Java runtime bundled with Android Studio. In a separate PowerShell terminal from the project root run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\start-kafka-local.ps1
```

Keep that terminal open. The broker listens only on `127.0.0.1:9092`, and Ctrl+C stops it. Its persistent development data is under `%LOCALAPPDATA%\ChubbAssessment\kafka-local`. On another machine, install a compatible Java runtime and download the [official Apache Kafka 3.9.2 binary](https://archive.apache.org/dist/kafka/3.9.2/), then set `KAFKA_HOME` and `JAVA_HOME` before running the script. This single-node Windows setup is for demonstration; during testing, deleting a topic caused the Windows broker to stop because it could not rename its log files. Use a supported, secured broker environment for production.

## Run the application

In an API terminal, set a connection string and signing key through environment variables. This example uses Windows Authentication for local development. For a server using SQL authentication, provide its credential through a secret manager or protected environment configuration; never commit it. Use a persistent, high-entropy signing secret on a deployed instance, rotate it securely, and use HTTPS. The `TrustServerCertificate` option below is for local development only.

```powershell
$env:ConnectionStrings__Claims = 'Server=localhost;Database=ChubbClaims;Integrated Security=true;TrustServerCertificate=true'
$keyBytes = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($keyBytes)
$rng.Dispose()
$env:Jwt__SigningKey = [Convert]::ToBase64String($keyBytes)
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5080'
$env:Kafka__Enabled = 'true'
$env:Kafka__BootstrapServers = '127.0.0.1:9092'
dotnet run --no-launch-profile --project backend/Claims.Api
```

In a second terminal:

```powershell
cd frontend
npm ci
npm start
```

Open `http://localhost:4200`. Select the country and sign in as its seeded admin. After changing the temporary password and signing in again, the admin can create officer and claimant accounts; each changes their generated temporary password on first sign-in. The API's development OpenAPI document is at `http://localhost:5080/openapi/v1.json`. The Angular API URL and CORS origin are currently hard-coded for local development.

## Design and security

- SQL Server has shared identity/tenant tables and separate country schemas. The tenant is taken from a validated token and resolved through the shared database, not a request parameter. Admins maintain claimant and officer accounts for their own tenant, officers handle their own tenant's claims without claimant maintenance, and claimants are restricted to their own claims. Admins can view aggregate workload but do not act as officers on claims.
- Authentication is required by default for mapped endpoints, with explicit exceptions for login, health, and development OpenAPI. Claimant claim responses omit internal actor and assignment identifiers and rowversions; claimant history omits actor identifiers. API responses have `Cache-Control: no-store`.
- Passwords use ASP.NET Core Identity's password hasher. Temporary passwords are random; first-login change is enforced server-side. Tokens are signed, expire in 15 minutes, and are checked against the active user and a version that changes on password change. No refresh tokens are implemented. Sign-out currently clears the browser's in-memory token; it does not revoke a copied token before expiry.
- Login and general API requests have in-process, per-IP rate limits. These are demonstrations, not a distributed defence, and require a trusted proxy strategy in deployment.
- The domain enforces the state transitions and a SQL Server rowversion detects stale edits. Submission uses a per-tenant SQL application lock and a transaction for least-workload assignment; ties use a deterministic officer ID order, not round robin. Assignment changes, review and decisions are audited transactionally.
- The web project (`Claims.Api`) contains HTTP controllers. `Claims.Application` contains contracts, MediatR commands, queries, handlers and focused interfaces; `Claims.Domain/Models` contains the claim model; `Claims.Infrastructure` implements SQL Server access, transactions, local identity, hashing and JWT issuing. Application handlers own role and ownership checks, validation, response shaping and claim workflow decisions. Commands and queries share one database; no event sourcing or separate read store is used. The prototype has not been independently security-reviewed.
- Tenant-specific required fields are developer-managed in `TenantFields.cs`; Malaysia requires phone number and incident location. Extension answers are validated and stored as JSON. The five other markets currently use only common fields; all use the same workflow.
- The summary is an operational sum of estimated losses on open claims grouped by currency, not an actuarial reserve. Currency validation checks the three-letter shape, not an authoritative ISO currency list; the UI assumes two decimal places.
- A claim and its outbox event are committed in one SQL transaction. A background publisher sends an event containing only its ID and version to Kafka; a consumer resolves the authoritative tenant and recipient from SQL and records a claimant notification before committing the Kafka offset. Delivery can be repeated, so `EventId` deduplicates notifications. The claimant UI polls for updates every five seconds while signed in. Kafka is not an email service, and email delivery is not implemented.

## Tests and known gaps

Run `dotnet test ChubbClaims.slnx`, `npm test -- --watch=false` in `frontend`, and `npm run build`. Run `backend/Claims.Tests/integration.ps1` in PowerShell 7; it creates a uniquely named SQL Server test database, tests the API, and removes the database in a `finally` block, including when a test fails. It uses Windows Authentication and `localhost`. If cleanup fails, the script reports the database name for manual removal.

To include a real Kafka delivery and duplicate-message test, start a dedicated test broker and set `CLAIMS_TEST_KAFKA_BOOTSTRAP`, `CLAIMS_TEST_KAFKA_JAVA` (the Java executable), and `CLAIMS_TEST_KAFKA_CLASSPATH` (the Kafka `libs\*` path) in the PowerShell 7 test terminal before running the integration script. The script creates and removes a uniquely named test topic and consumer group. Do not use a production broker for this test. To exercise the unavailable-broker case instead, set `CLAIMS_TEST_KAFKA_UNAVAILABLE=true` without `CLAIMS_TEST_KAFKA_BOOTSTRAP`.

Important remaining work includes robust migration orchestration across tenant schemas; exhaustive tenant isolation, assignment-concurrency, rate-limit and authorization tests; a production identity provider, HTTPS, secure configuration, account recovery and account-level lockout; deployment and monitoring; and a full accessibility and independent security review. Kafka's local broker is plaintext and unauthenticated; production requires TLS, authentication, topic ACLs, suitable retention, monitoring, and a retry/dead-letter strategy. Publishing is at-least-once, not exactly-once; notifications are deduplicated by event ID. With Kafka disabled the outbox grows until the worker is enabled and processes it. The local login performs dummy hash verification for unknown accounts to reduce one timing signal, but this does not eliminate all timing differences. Schema separation does not by itself provide independent database security: all requests currently use one database connection identity. Validate the supplied assumptions with the business before production.

The assessment brief also describes requesting additional information. That feature, external email, and settlement payment are not implemented. REST supports the synchronous operations; Kafka handles asynchronous claim-submission notifications.

See [the walkthrough guide](docs/WALKTHROUGH.md), [planning record](docs/PLANNING.md), and [AI working journal](docs/AI_WORKING_JOURNAL.md) for the demonstration, decisions and trade-offs.
