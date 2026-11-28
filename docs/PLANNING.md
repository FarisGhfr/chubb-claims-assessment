# Claims platform planning

## Assessment and working approach

- Source: Chubb APAC Engineering Fullstack Developer take-home brief in the user's Downloads folder.
- Submission: 28 November 2026 at 3:00 pm Malaysia time. The brief targets 2–3 hours and caps work at 5 hours; the user aims to finish in under one hour.
- Work one decision at a time and use diagrams to explain choices. Prioritise backend quality; be candid about what is implemented and what remains.
- Deliverables include a locally runnable application, meaningful Git history, an AI working journal, and a panel walkthrough. The brief requires Angular and C#/.NET or Java; the user selected Angular and .NET 10.

## Agreed scope and architecture

- Latest Angular at implementation time, .NET 10 backend, SQL Server, and Entity Framework Core. Verify current tooling and versions before implementation.
- Use a locally installed SQL Server and include a database setup `.sql` script and instructions in the repository; no Docker requirement. Verify setup against a fresh database. Development access may use Windows Authentication; the application server will use SQL Server credentials supplied through secure external configuration, not committed secrets. Exact connection details remain to be established.
- The initial setup script creates all six tenant schemas and baseline tables. Version subsequent database changes and avoid destructive reinitialization of existing data.
- Production-oriented backend: Clean Architecture, CQRS and mediator, signed JWT, role-based access control, rate limiting, pagination, sorting, and filtering. Implementation details and production limitations remain to be designed.
- A local token issuer for the demonstration; document the limitations and a path to an external identity provider. Do not include sensitive data in tokens.
- Use short-lived access tokens without refresh tokens initially; users sign in again after expiry. Token lifetime and revocation limitations remain to be defined.
- One country is one tenant, an assumption based on the brief's six markets, not a verified fact about Chubb. Tenants: Malaysia (`my`), Singapore (`sg`), Cambodia (`kh`), Indonesia (`id`), Philippines (`ph`), Thailand (`th`). Each has a SQL Server schema. A shared user-to-tenant mapping determines tenant access. Schema names must be resolved from trusted server-side tenant records.
- Each user belongs to one tenant. Officers access only their own tenant's claims and claimant profiles; all officers in a tenant can review and decide its claims. Claimants can access only their own claims. No cross-country officer access.
- Users select their country at login. Verify account membership server-side before issuing a token.

## Claim workflow and data

```mermaid
stateDiagram-v2
    [*] --> Submitted: Claimant submits
    Submitted --> InReview: Officer starts review
    InReview --> Approved: Officer approves
    InReview --> Rejected: Officer rejects
```

- Common submission fields: motor or property, policy number, incident date, description, estimated loss amount and currency. Generate claim reference; record claimant and submission time.
- Malaysia requires additional claimant phone number and incident location. Other five tenants use common fields. Configure market-specific fields and enforce rules on the backend as well as presenting them in Angular. Storage and configuration details remain open.
- Tenant field rules are developer-managed configuration in the initial version; an administration interface is future work.
- Store configured tenant-specific claim answers in validated JSON extension data; keep common fields in normal columns. Consider dedicated columns or indexes for extension fields that later require frequent search or reporting.
- Approval requires a settlement amount; decision note optional. Rejection requires a reason. Record deciding officer and time; make decision visible to claimant. Approval is not payment. Approved/rejected are terminal in the initial workflow.
- On submission, automatically assign the claim to an eligible active officer in the same tenant with the fewest open claims. Submitted and In Review count as open; Approved and Rejected do not. All officers in the tenant retain permission to review and decide claims. If no active officer is available, accept the claim as Submitted and unassigned, visible in the officer workload. Tie-breaking, concurrent assignment, and how an unassigned claim is subsequently picked up remain to be decided and tested; round-robin tie-breaking was suggested but not agreed.
- Officers can assign unassigned claims to themselves or assign claims to other eligible officers in the same tenant. Officers can reassign Submitted or In Review claims; record the previous and new officer, actor, and time in the audit trail. Assignment alone does not start review. Target eligibility needs precise implementation.
- Use optimistic concurrency for claim updates. Reject stale updates with a clear conflict response so the user can reload and review the current claim; test competing changes. This does not by itself resolve concurrent least-workload assignment across multiple claims.
- Display currency like `MYR 10,000.00`; store amount and currency separately. Group estimated open exposure by currency; it is an operational estimate, not a full actuarial reserve. Confirm precise definitions and currency rules during design.
- Officer summary includes all officers' claims within the signed-in officer's country/tenant only: open and unassigned counts and estimated open exposure grouped by currency. Open means Submitted or In Review. Never aggregate across tenants for officers.
- Officer workload list displays claim reference, type, status, submission date, assigned officer, estimated loss and currency; supports status and assigned-officer filters (including unassigned), sorting, and pagination.
- Audit important claim actions with actor, action, and timestamp; no passwords or tokens in audit records or logs.
- Officers see the full audit timeline for claims in their tenant. Claimants see a simplified history of their own claim and its decisions; the exact fields exposed still need definition.

## Claimant onboarding

- Identity records and tenant membership in a shared schema; tenant-specific claimant profiles and claims in the tenant schema.
- A tenant admin creates claimants only within their tenant. Generate a strong temporary password, display it once, and assume the admin provides credentials outside the system. No email flow initially. The user explicitly corrected the earlier officer-maintenance decision.
- Force a password change before the claimant may use claim endpoints, enforced by the backend. Store only salted password hashes using ASP.NET Core Identity's proven password-hashing implementation; never log credentials.
- Create one development admin per tenant through local setup. An admin can create officers and claimants in their tenant. Keep demo credentials out of production.

## Open design and implementation questions

- Configuration model for tenant-specific fields, validation and storage, and how migrations are applied across common and tenant-specific schemas.
- Secure local SQL Server connection setup; never commit secrets. Authentication/token revocation, first-login enforcement, and tenant isolation details.
- Exact role policies, API contract, pagination/sorting/filtering rules, exposure definition, audit detail and testing strategy.
- Time-box and prioritise work: the requested production-oriented scope may exceed the user's one-hour goal. Make omissions explicit rather than implying production readiness.
- Six markets are user-selected demo tenants, not confirmed by the assessment as Chubb's actual market list.

## Implementation progress — 27 November 2026

- User approved implementation with security and isolation first. Installed a local .NET 10 SDK, scaffolded Angular 22.3, and created the dedicated `ChubbClaims` database. The supplied `localhost\MSSQLSERVER` connection did not work; default instance `localhost` works with Windows Authentication.
- Created the six schemas with `database/001_initial.sql`. The initial database has no demo officers until the setup command is run; setup prints temporary passwords once.
- Implemented the core demo workflow, local identity and first-password change, tenant-scoped claims, least-workload assignment, officer reassignment, audit, summary and UI. Claim submission uses a mediator command; other routes are not yet fully separated into CQRS handlers. See README for limitations.
- Unit and integration checks have passed, including tenant isolation and stale update protection. Integration tests create separate SQL databases and clean them up after the run; they do not modify the main development database.
- Git author was initially set to the wrong credential-helper account, then corrected to `FarisGhfr` at the user's request. Existing local commit attribution was corrected before the private repository was created.

## Security and tenant isolation review

- Corrected Git identity to `FarisGhfr` at the user's request and pushed the repository privately. Authentication is now the default for endpoints, except explicit anonymous endpoints. API responses are marked no-store and claimant responses omit internal assignment and actor IDs and concurrency tokens.
- Added integration checks for anonymous access, claimant permissions, same-tenant claimant ownership, cross-tenant read and update, token signature tampering, forced password change and login throttling. Dummy password-hash verification reduces a login timing signal for unknown accounts.
- This is targeted verification, not a security certification. Database permissions, HTTPS deployment, account lockout, independent assessment, and broader negative and concurrency testing remain open; see README.

## Architecture restructuring

- User chose HTTP controllers in the web project and API contracts outside the Domain layer. Domain business models are under `Claims.Domain/Models`.
- The web project dispatches application commands and queries with the MediatR package. Controllers contain no direct SQL. Infrastructure contains SQL Server and local authentication implementations, and is referenced at the composition root.
- Claims and authentication handlers now own workflow decisions through focused persistence, identity, password, and token interfaces; infrastructure implements SQL access, transactions, hashing and JWT creation. Password changes use an optimistic update to prevent concurrent overwrites. The API composition root validates tokens through an identity interface rather than directly using EF Core.
- CQRS separates request types and handlers, but uses one database; it is not event sourcing or a separate read store. The architecture remains a prototype pending broader concurrency testing, deployment hardening, and independent security review.

## Demonstration readiness — 28 November 2026

- Fixed Angular sign-out and expired-session handling to clear sensitive, tenant-specific component state. Disabled duplicate actions while a request is in progress.
- The claimant creation screen labels one-time credentials with the username, clears old credentials on a new attempt, and the claim form resets after successful submission. If the subsequent list refresh fails, the UI still reports that submission succeeded.
- Added `docs/WALKTHROUGH.md` for the candidate's demo and discussion. Local `ChubbClaims` has six tenant schemas but no demo accounts; run the documented setup utility to create officers and capture their one-time passwords.
- Corrected README signing-key generation for Windows PowerShell 5.1 after the user encountered a missing static overload; the integration test script separately requires PowerShell 7.
- Fixed a zoneless Angular rendering issue where delayed API responses did not update the screen or re-enable controls. Added delayed success and error rendering tests; user-facing confirmation of the fix is still needed.

## Navigation and account roles — 28 November 2026

- User requested a more complete interface with Dashboard, Claimants, and Settings, and added a tenant Admin role. User corrected the earlier agreement: officers do not maintain claimants. Only admins may list or create claimant accounts and create officers; officers handle claims in their own tenant; claimants handle their own claims.
- Setup creates one admin per tenant, preserving pre-existing officers. Admin sees tenant-wide aggregate counts but cannot open or decide officer claims. Settings allows a signed-in user to change their own password.
- Added a non-destructive `002_admin_role.sql` migration and checked it twice against a disposable database with an existing account. Before applying it to the local development database, backed up and verified `ChubbClaims`; the six existing officer accounts remained present afterward. No development admin was provisioned automatically; setup shows one-time passwords to the user.
- Verification: 21 backend tests, 11 frontend tests, frontend build, and SQL integration checks passed, including Admin-only claimant maintenance and normal password changes. Test databases were removed. The login page was visually checked; authenticated pages still need a hands-on browser check. The user-run API must be restarted to load the new backend.

## Kafka notifications — 28 November 2026

- Claim submission stores a minimal event in `shared.ClaimEventOutbox` atomically with the claim and audit. When Kafka is enabled, an outbox publisher sends the event ID and version; a consumer uses the trusted outbox record to write one tenant-and-claimant-scoped in-app notification, and only then commits its offset. `EventId` deduplicates replayed messages. The Angular claimant dashboard polls for notifications every five seconds.
- Verified with an actual local Kafka 3.9.2 broker, including duplicate event delivery and recovery after a previously unavailable topic was created, and separately with Kafka enabled but the broker unavailable. Tests use and remove dedicated topics, temporary SQL databases and broker data. These tests demonstrate the exercised cases, not general exactly-once delivery or production readiness.
- The claim-events migration was applied to local development only after a verified backup. Fresh installations now include it in `database/001_initial.sql`; existing installations can use `database/migrations/003_claim_events.sql`. Kafka is opt-in and uses a local plaintext broker for demonstration; email is not implemented. Broker authentication, TLS, retention, observability, failure routing, production deployment and an independent security review remain open.
- The temporary Windows Kafka broker stopped when deleting a test topic due to a log-file rename failure. The exercised message and duplicate-delivery checks passed before cleanup, but this broker setup is not a reliable production choice. Test database, topic/group and temporary broker data were removed.

## Reviewer setup and launcher — 28 November 2026

- Fresh setup uses one initial SQL file. Older upgrade scripts remain in `database/migrations` for existing installations. A Windows setup script checks prerequisites and connectivity, builds the application, creates a fresh database and displays one-time tenant admin passwords. It preserves compatible existing databases and accounts, with an explicit option to create missing admins.
- The Windows launcher provides setup, prerequisite checks and controls for the frontend, API and optional Kafka. It stops only processes started by that launcher. Its port indicators are not full service health checks; Kafka and Java remain separate prerequisites.
- Fresh setup, repeat setup and explicit admin reseeding were tested with disposable databases; passwords remained unchanged on repeat, and test databases and snapshots were removed. API and frontend launch scripts served their endpoints in isolated tests. GUI controls still need an interactive desktop check.
- Prerequisite checks validate Kafka files and Java when Kafka is selected; whether a process is listening on the broker port is reported separately and does not block setup. Runtime and broker identity are not verified by this check.
- Setup checks for this project's running esbuild process before reinstalling frontend dependencies and explains how to stop it. Other file locks can still prevent installation; the error suggests checking permissions or antivirus.
- Kafka is now part of the standard reviewer setup and API startup. The launcher checks its prerequisites and starts all three services without a Kafka checkbox; the prerequisite check does not require the broker to be running. Earlier opt-in notes describe the previous implementation.
- Initial setup now always creates missing tenant admins for a compatible database and preserves existing credentials. The launcher has no separate admin creation option; earlier optional reseeding notes describe the previous behavior.
- Prerequisite checking only checks the required software; SQL connectivity and database compatibility are checked during setup, while service status belongs in the launcher.
- The launcher links to a local installation guide with official downloads. The prerequisite check lists all detected missing components in one run; it does not install software or validate Java compatibility. SQL Server connectivity is checked during setup, not by the software check.
- The launcher checks both IPv4 and IPv6 loopback ports for service status. Claim submission now shows inline field validation, including Malaysia's configured fields, and displays API validation-problem messages. Other forms still rely primarily on server-side validation.
- The loopback check now creates a socket for each address family explicitly: Windows PowerShell 5.1 did not detect the actual IPv6 frontend with the previous implementation. Verified against the running frontend and an IPv4 listener under PowerShell 5.1.
- Claim approval and rejection now create transactional outbox events and claimant notifications. Migration 004 adds an event type and enqueues historical decisions once; fresh installations include the column in the initial SQL. The local database was upgraded after a verified backup. The existing approval event was published and its notification recorded; the updated API and UI still need a user-facing check after restart.
- The officer reassignment dropdown excludes the signed-in officer and the current assignee, and shows an empty-state message when no other officers are available. This is a UI behavior; the API's existing assignment authorization remains unchanged.
- Normal sign-in uses tab session storage so a browser refresh restores the session and reloads data. The token expires after 15 minutes; logout and expired sessions clear storage. Initial password-change sessions are not persisted, and session storage is accessible to browser scripts. Production needs a hardened authentication design and XSS defenses.
