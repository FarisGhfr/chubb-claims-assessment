# Claims workspace application overview

Claims Workspace is a local full-stack prototype for reporting and managing motor and property insurance claims across six APAC markets. It demonstrates tenant isolation, role-based workflows, a .NET API, an Angular interface, and an asynchronous Kafka notification flow. It is an assessment prototype, not a production-ready insurance system.

## Features

- **Tenant administrator:** creates and views officers and claimants within their own market and sees aggregate workload and estimated exposure. Temporary credentials are generated and must be changed on first sign-in.
- **Claimant:** submits a claim, views only their own claims and decisions, and sees in-app submission, approval and rejection notifications when Kafka processing is enabled.
- **Claims officer:** views the tenant workload, filters, sorts and pages through claims, starts review, assigns or reassigns open claims, and approves or rejects them. Rejection requires a reason; approval records a settlement amount but does not make a payment.
- **Common controls:** country selection at sign-in, password change in Settings, role-specific navigation, claim activity history, stale-update protection, and tenant-specific fields. Malaysia additionally requires a phone number and incident location.

The initial status workflow is `Submitted → In Review → Approved` or `Rejected`. New claims are assigned to the active officer with the fewest submitted or in-review claims; ties are resolved by officer ID. If there is no active officer, the claim is accepted as unassigned. Officers can manually assign or reassign open claims within their own market.

## Architecture

```mermaid
flowchart LR
    UI[Angular] -->|REST| API[ASP.NET Core controllers]
    API --> M[MediatR commands and queries]
    M --> A[Application handlers and interfaces]
    A --> D[Domain claim rules]
    A --> I[SQL Server and identity implementations]
    I --> DB[(SQL Server)]
    DB -->|Transactional outbox| P[Kafka publisher]
    P --> K[(Kafka)]
    K --> C[Notification consumer]
    C --> DB
```

- **Frontend:** Angular 22, with views for dashboard, account administration and settings.
- **Backend:** .NET 10 and ASP.NET Core. Controllers dispatch MediatR commands for changes and queries for reads. The application layer depends on interfaces; infrastructure implements SQL Server persistence, password hashing and JWT creation.
- **Domain:** the claim model enforces allowed status transitions and decision rules. The API maps data to role-appropriate contracts rather than returning internal claim details to claimants.
- **Database:** SQL Server with shared identity and event tables, and a schema for each market: Malaysia, Singapore, Cambodia, Indonesia, Philippines and Thailand. The assessment does not name the markets; this list and one-country-one-tenant mapping are assumptions chosen for the demo.
- **API contract:** HTTP/JSON. When the API is running in development, its OpenAPI document is at `/openapi/v1.json`.

## Security and data isolation

The user selects a market at login, and the server verifies account membership before issuing a signed, short-lived JWT. Subsequent requests use the authenticated user and server-side tenant mapping; they do not trust a client-supplied schema. Authentication is required by default, and roles and ownership are checked server-side. Claimant claim responses and history omit internal officer and audit identifiers.

Passwords are salted and hashed using ASP.NET Core Identity. A strong temporary password is shown once; the backend requires a password change before normal use. Password changes invalidate prior tokens through a token version check. Login and general API traffic have in-process rate limits. API responses use `Cache-Control: no-store`. A SQL Server rowversion rejects stale claim edits, and a per-tenant SQL application lock serializes automatic assignment during submission.

These controls have limits: the demo uses a local token issuer, one database identity across schemas, in-process rate limiting, and local HTTP/plaintext Kafka. A production design needs HTTPS, a supported identity provider, stronger database permissions, secured Kafka with TLS and ACLs, secret management, monitoring, account recovery and lockout, and an independent security review. The access token is stored in browser session storage to survive tab refresh and is accessible to browser scripts. Signing out clears it but does not revoke a copied token before expiry. Tokens expire after 15 minutes and there is no refresh token.

## Kafka and notifications

When a claim is submitted, the claim, audit entry and event outbox row are saved in the same SQL transaction. When Kafka is enabled, a background publisher sends the event ID and version. A consumer looks up the authoritative tenant and claimant from the outbox, writes an in-app notification, and commits its Kafka offset after processing. Notifications use the event ID for deduplication.

Delivery is **at least once**, not exactly once. If Kafka is unavailable, claim submission still succeeds and its event remains pending for retry; if Kafka is disabled, pending events accumulate until it is enabled. The claimant screen polls for updates. Email is not implemented, and Kafka itself does not send email. Kafka's local Windows demo broker stopped during a test-topic deletion because of a log-file rename failure; use a supported broker environment for production.

## Setup and verification

Run `setup.ps1` from the project root on Windows to check prerequisites and initialize a fresh database and tenant admins. It prints one-time passwords only when accounts are created. The [README](README.md) contains the command, Kafka setup and test instructions. [database/001_initial.sql](database/001_initial.sql) is the single script for a fresh database; `database/migrations/` contains historical upgrades for existing installations.

The project has backend and frontend unit tests, plus API integration tests against disposable SQL databases. The Kafka integration tests have exercised message delivery, retry after a topic became available, duplicate-message deduplication and tenant isolation. Test resources are cleaned up. The [walkthrough guide](docs/WALKTHROUGH.md) and [AI working journal](docs/AI_WORKING_JOURNAL.md) record the demo and development decisions.

## Deliberate omissions

Requesting additional information, email delivery, payment processing, comprehensive multi-schema migration orchestration, full currency validation and production operations are not implemented. Exposure is the sum of estimated losses for open claims grouped by currency; it is not an actuarial reserve. There is no separate Kafka-backed reporting read model or event sourcing. Further work includes broader concurrent and failure-case tests and a hands-on review of authenticated UI screens.

## Reviewer launcher

On Windows, `launch.cmd` opens a local control window for prerequisite checks, one-time setup, API, frontend and Kafka. Setup displays generated admin passwords in a separate window. Service status is based on the process started by the launcher and whether its local port is open; an occupied port alone does not identify a service. The launcher only stops processes it started. Kafka and Java must be installed separately.
