# Claims workspace assessment

A local demonstration of a country-scoped insurance claims workflow. A tenant admin creates officers and claimants; a claimant signs in, changes the temporary password, and submits a claim; an officer reviews and decides it. This is an assessment prototype, not a production deployment.

## Quick setup for reviewers

- .NET 10 SDK; Node.js compatible with Angular 22 and npm.
- SQL Server and `sqlcmd`, or another way to execute the SQL script. The script requires permission to create schemas and tables in a new dedicated database.
- Windows PowerShell 5.1 or PowerShell 7. The integration test script requires PowerShell 7.

If a prerequisite is missing, select **Installation guide** in the launcher or open [the prerequisite guide](docs/prerequisites.html) for official downloads and Windows instructions. The check reports all detected missing components together. Installers may require administrator rights and internet access; after installation, close and reopen the launcher so it picks up updated environment variables. The check detects files and executable versions where stated; SQL Server connectivity is tested during setup.

On Windows, double-click [launch.cmd](launch.cmd) to open the local launcher. Stop any existing frontend for this project before setup, because npm must replace its dependencies. Select **Check prerequisites**, then **Run one-time setup**. Setup opens a separate window: save the generated admin passwords before closing it. Once setup succeeds, use **Start all services** and **Open application**. The launcher shows API, frontend and Kafka ports and has individual start, stop and log controls. It only stops processes it started; closing it stops those processes. Port indicators check connectivity, not service identity or full health.

Kafka is part of the standard setup. Install the Kafka and Java prerequisites described below, then run the prerequisite check and setup. Kafka does not need to be running for either step. Start it from the launcher before using asynchronous notifications.

Alternatively, from the project root run the one-time setup in a terminal:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\setup.ps1
```

The script checks the SDK, supported Node.js and npm, `sqlcmd`, SQL Server connectivity, and the Kafka and Java files. It restores packages, builds the frontend, creates a **new** `ChubbClaims` database using [one SQL script](database/001_initial.sql), and creates the six tenant admins. It shows generated passwords once; save them securely. It prints the exact commands to start the API and frontend when it finishes.

If `ChubbClaims` already exists and has the expected schema, setup creates any missing tenant admins and preserves existing accounts and passwords. Existing passwords cannot be recovered. An incompatible existing database is refused. For a different Windows-authenticated SQL Server instance or a different fresh database name, pass `-SqlServer 'SERVER\INSTANCE' -Database 'ClaimsDemo'`. Use `-CheckOnly` to inspect prerequisites without installing packages or changing the database. Setup checks for local Kafka files and a Java executable. SQL Server credentials and non-Windows operating systems are not supported by the setup script.

For an older existing database, back it up and apply the applicable scripts under `database/migrations/` manually; the one-time setup does not upgrade existing databases. The initial SQL file is not intended to run against an existing schema.

## Start the application

After setup, start the API and frontend in **separate PowerShell terminals** from the project root, and keep both open:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\start-api.ps1
```

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\start-ui.ps1
```

For a non-default database or server, use the API command printed by setup. Open `http://localhost:4200`, select the country and sign in as its seeded admin. Change the temporary password, then sign in again. An admin can create officer and claimant accounts, and each user changes their generated temporary password on first sign-in. The API's development OpenAPI document is at `http://localhost:5080/openapi/v1.json`. The Angular API URL and CORS origin are currently hard-coded for local development.

Each local API launch generates a fresh signing key in memory, so existing sessions are invalidated on restart. The local launcher uses Windows Authentication and trusts the local SQL Server certificate; production requires a secure database connection, protected persistent secrets and HTTPS.

## Start local Kafka

Kafka is used for asynchronous in-app notifications when a claim is submitted, approved or rejected. If it is unavailable, claim actions still succeed and their outbox events remain pending for a later retry. Notifications appear once Kafka is running and the consumer processes them. This project does not send email.

For this Windows development machine, Apache Kafka 3.9.2 has been extracted under `%LOCALAPPDATA%\ChubbAssessment\kafka_2.13-3.9.2`; the script can use the Java runtime bundled with Android Studio. In a separate PowerShell terminal from the project root run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\start-kafka-local.ps1
```

Keep that terminal open. The broker listens only on `127.0.0.1:9092`, and Ctrl+C stops it. Its persistent development data is under `%LOCALAPPDATA%\ChubbAssessment\kafka-local`. On another machine, install a compatible Java runtime and download the [official Apache Kafka 3.9.2 binary](https://archive.apache.org/dist/kafka/3.9.2/), then set `KAFKA_HOME` and `JAVA_HOME` before running the script. This single-node Windows setup is for demonstration; during testing, deleting a topic caused the Windows broker to stop because it could not rename its log files. Use a supported, secured broker environment for production.

The local API startup script enables Kafka automatically. If Kafka becomes unavailable, claim events remain in the outbox until delivery can resume.

## Design and security

- SQL Server has shared identity/tenant tables and separate country schemas. The tenant is taken from a validated token and resolved through the shared database, not a request parameter. Admins maintain claimant and officer accounts for their own tenant, officers handle their own tenant's claims without claimant maintenance, and claimants are restricted to their own claims. Admins can view aggregate workload but do not act as officers on claims.
- Authentication is required by default for mapped endpoints, with explicit exceptions for login, health, and development OpenAPI. Claimant claim responses omit internal actor and assignment identifiers and rowversions; claimant history omits actor identifiers. API responses have `Cache-Control: no-store`.
- Passwords use ASP.NET Core Identity's password hasher. Temporary passwords are random; first-login change is enforced server-side. Tokens are signed, expire in 15 minutes, and are checked against the active user and a version that changes on password change. No refresh tokens are implemented. A normal sign-in stores the token in browser session storage so refreshing the tab restores the session; signing out clears it but does not revoke a copied token before expiry. Browser scripts can access session storage, so a production system should use a hardened authentication design and strong XSS protections.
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

The assessment brief also describes requesting additional information. That feature, external email, and settlement payment are not implemented. REST supports the synchronous operations; Kafka handles asynchronous claim notifications.

See [the walkthrough guide](docs/WALKTHROUGH.md), [planning record](docs/PLANNING.md), and [AI working journal](docs/AI_WORKING_JOURNAL.md) for the demonstration, decisions and trade-offs.
