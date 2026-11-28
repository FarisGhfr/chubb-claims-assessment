# Claims assessment walkthrough

This guide supports the panel discussion and a local demonstration. Review the code and practise the steps yourself before presenting; it describes an assessment prototype, not a production-ready platform.

## Demonstration preparation

Follow the [README](../README.md) to create the database and run the setup utility once, then start the API and Angular application. The utility prints one temporary officer password per tenant only when that account is first created. Store the Malaysia password securely; do not add credentials to the repository or AI journal. If accounts already exist and their passwords are unknown, setup cannot recover them.

Use the Malaysia tenant for the main demonstration. Have two browser sessions available, for example one normal window for the officer and one private window for the claimant. This avoids switching users repeatedly. The UI stores the token in memory, so refreshing a window signs that user out.

## Suggested demo

1. Sign in as the Malaysia officer using the temporary password. Change it when prompted, then sign in again with the new password. Explain that the backend enforces this change and invalidates the old token.
2. Create a claimant. Note the generated temporary password, which is displayed once, and open a private browser window.
3. Sign in as the claimant, change the temporary password, and sign in again. Submit a motor or property claim. Include the Malaysia-specific phone and incident location fields.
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
- One country is treated as one tenant for the demonstration. The country selected at login is checked against the account; later requests use the signed token and server-side tenant mapping. A claimant can only view their own claims, while an officer can view their own tenant's workload.
- Each country has a schema. Malaysia has two configured additional fields; other markets currently use the common fields and workflow. Schema isolation is not a substitute for database-level isolation: the current API uses one shared database identity.
- New claims go to the active officer with the fewest open claims; ties use officer ID ordering. If none are active, the claim is unassigned. A SQL application lock serializes submissions within a tenant, and rowversion detects stale claim updates.
- REST is used for the synchronous operations in this prototype. Kafka is not implemented. A future event could trigger notifications or reporting, with reliable delivery and idempotency designed before claiming that capability.

## Trade-offs to explain

- The local token issuer, in-memory rate limits, local HTTP configuration, lack of account recovery and lack of distributed deployment controls are demonstration choices. A production identity provider, HTTPS, secure secret management, monitoring and independent security review remain necessary.
- There is no workflow for requesting additional information, no email delivery, no payment processing, and no Kafka integration. The assessment deliberately asks candidates to prioritise rather than build everything.
- Tenant-specific workflow rules, fully automated multi-schema migrations, more complete currency validation, and concurrency and cross-tenant security testing remain future work. The UI assumes two decimal places for display.
- Signing out clears the browser's in-memory session; a copied token remains valid until expiry unless the account's token version changes.
- The SQL script is for a fresh database. Test databases are created separately and automatically removed by the integration test. The main development database is not test cleanup data.

## Evidence available

The [README](../README.md) lists startup and test commands. The [planning record](PLANNING.md) documents the chosen assumptions, and the [AI working journal](AI_WORKING_JOURNAL.md) records prompts, decisions, corrections and limitations. Check the current Git status and push any intended commits before submission.
