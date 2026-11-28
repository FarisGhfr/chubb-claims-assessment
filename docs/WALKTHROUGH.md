# Claims assessment walkthrough

This guide supports the panel discussion and a local demonstration. Review the code and practise the steps yourself before presenting; it describes an assessment prototype, not a production-ready platform.

## Demonstration preparation

Follow the [README](../README.md) to create the database and run the setup utility once, then start the API and Angular application. The utility prints one temporary admin password per tenant only when that account is first created. Store the Malaysia password securely; do not add credentials to the repository or AI journal. If accounts already exist and their passwords are unknown, setup cannot recover them.

To demonstrate Kafka notifications, start the local broker and enable Kafka for the API as described in the README. The Windows broker is a demonstration setup; topic deletion caused a broker shutdown during testing, so use a supported broker environment for production.

Use the Malaysia tenant for the main demonstration. The setup utility creates an `admin` account for each tenant. Use it to create an officer and claimant first, then use separate browser sessions for the officer and claimant. A normal sign-in survives refresh in the same tab until the token expires; first-login password changes still require signing in again.

## Suggested demo

1. Sign in as the Malaysia admin using the temporary password. Change it when prompted, then sign in again with the new password. Explain that the backend enforces this change and invalidates the old token.
2. In the Officers and Claimants sections, create one of each. Record each generated temporary password securely; it is shown once. Sign in as the officer, change that password, then sign in again.
3. In a separate browser session, sign in as the claimant, change the temporary password, and sign in again. Submit a motor or property claim. Include the Malaysia-specific phone and incident location fields. If Kafka is running, the submission notification should appear after background processing and the next UI poll.
4. Return to the officer window and refresh the workload. Open the new claim, show its assignment and audit history, and start the review. Enter an approved amount and decision note, then approve it.
5. Return to the claimant window, refresh the claim list, and open the claim. Show the decision and simplified history. Explain that approval is recorded as a decision; no payment is made.
6. Point out the officer summary and explain that exposure is the sum of estimated losses on open claims, grouped by currency. It is an operational estimate rather than an actuarial reserve.

## Architecture narrative

```mermaid
flowchart LR
    UI[Angular] --> API[ASP.NET Core controllers]
    API --> M[MediatR]
    M --> APP[Application handlers]
    APP --> DOMAIN[Domain model and rules]
    APP --> PORT[Application interfaces]
    PORT --> INFRA[SQL Server and identity implementations]
    INFRA --> DB[(Shared identity and tenant schemas)]
```

- Controllers handle HTTP and pass commands or queries through MediatR. Application handlers apply workflow and authorization rules through interfaces. The domain model enforces claim transitions; infrastructure provides SQL Server, transaction, password-hashing and token implementations.
- One country is treated as one tenant for the demonstration. The country selected at login is checked against the account; later requests use the signed token and server-side tenant mapping. Admins create users for their own country, officers handle their own country's claims, and claimants can only view their own claims. Officers cannot maintain claimant accounts.
- Each country has a schema. Malaysia has two configured additional fields; other markets currently use the common fields and workflow. Schema isolation is not a substitute for database-level isolation: the current API uses one shared database identity.
- New claims go to the active officer with the fewest open claims; ties use officer ID ordering. If none are active, the claim is unassigned. A SQL application lock serializes submissions within a tenant, and rowversion detects stale claim updates.
- REST is used for synchronous claim operations. Claim submission also writes an event to an outbox in the same database transaction; a publisher sends its ID to Kafka, and an idempotent consumer writes an in-app notification. The consumer commits its offset after processing. This is at-least-once delivery with deduplication, not exactly-once processing.

## Trade-offs to explain

- The local token issuer, in-memory rate limits, local HTTP configuration, lack of account recovery and lack of distributed deployment controls are demonstration choices. A production identity provider, HTTPS, secure secret management, monitoring and independent security review remain necessary.
- There is no workflow for requesting additional information, no email delivery, and no payment processing. Kafka currently handles in-app submission notifications only. The assessment deliberately asks candidates to prioritise rather than build everything.
- Tenant-specific workflow rules, fully automated multi-schema migrations, more complete currency validation, and concurrency and cross-tenant security testing remain future work. The UI assumes two decimal places for display.
- Signing out clears the browser's session-storage token; a copied token remains valid until expiry unless the account's token version changes. Session storage is accessible to browser scripts, so XSS protections are important.
- The SQL script is for a fresh database. Test databases are created separately and automatically removed by the integration test. The main development database is not test cleanup data.

## Evidence available

The [README](../README.md) lists startup and test commands. The [planning record](PLANNING.md) documents the chosen assumptions, and the [AI working journal](AI_WORKING_JOURNAL.md) records prompts, decisions, corrections and limitations. Check the current Git status and push any intended commits before submission.
