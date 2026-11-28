# AI working journal

## Planning session — 27 November 2026

- Asked AI to help plan the Chubb full-stack assessment, explain recommendations, ask decisions one at a time, and use diagrams.
- Accepted a reduced claim lifecycle: Submitted, In Review, Approved or Rejected, with approval distinct from payment.
- Chose latest Angular and .NET 10. Requested emphasis on backend architecture, security, standards, and common list features.
- Selected a local JWT issuer for now, two roles, and SQL Server instead of the AI's suggested PostgreSQL.
- Chose schema-per-country multitenancy and a shared user-to-tenant mapping. Clarified one country is one entity and officers do not need cross-country access.
- Challenged the idea of identical country schemas and workflows because markets may have different procedures and fields. Decided to configure Malaysia with two additional required fields while other tenants use the common workflow initially.
- Chose officer-created claimant accounts with generated temporary passwords and mandatory first-login password changes. Requested secure password hashing.
- Selected Malaysia, Singapore, Cambodia, Indonesia, Philippines, and Thailand as demonstration tenants; agreed on country selection at login, approval amount, rejection reason, and a claim audit trail.
- Accepted `MYR 10,000.00` as the display convention. Group exposure by currency to avoid adding amounts of different currencies.
- Preferred a simplified claim history for claimants; officers retain the full audit timeline for their tenant.
- Agreed to developer-managed configuration for tenant-specific field rules initially; an admin interface can come later.
- Accepted validated JSON extension data for tenant-specific claim answers, with common fields kept in database columns.
- Agreed to short-lived access tokens with no refresh tokens initially, accepting that users must sign in again after expiry.
- Chose local SQL Server and a repository setup script instead of adding Docker. Authorized development access using Windows Authentication; application server credentials must stay outside the repository.
- Agreed that the initial database setup script creates all six tenant schemas and baseline tables; subsequent changes should be versioned.
- Requested automatic officer assignment based on pending workload and chose least workload first. Submitted and In Review claims were proposed as the workload count. Tie-breaking and failure cases remain open.
- Agreed to accept a submitted claim as unassigned when no active officer is available, and show it in the officer workload.
- Accepted manual pickup of unassigned claims and requested that officers also be able to assign claims to other officers. Assignments should be audited and stay within the tenant.
- Agreed to permit reassignment while claims are Submitted or In Review and to audit both previous and new officer.
- Accepted optimistic concurrency and a clear conflict response for stale claim updates to prevent silent overwrites.
- Accepted the proposed officer workload columns, status and assignee filters including unassigned claims, sorting, and pagination.
- Clarified that the summary covers the officer's whole country/tenant, not other countries, and requested a faster planning pace.

## Implementation — 27 November 2026

- Authorized implementation prioritising security and tenant isolation, then the claims workflow, UI and tests. The initial SQL Server name failed, but the default instance at `localhost` was reachable with Windows Authentication.
- Installed .NET 10 locally and selected Angular 22.3.0 after checking the current registry. Created a dedicated development database and included a setup script; an early SQL syntax error was fixed and the script was rerun successfully.
- Implemented signed short-lived JWTs, Identity password hashing, mandatory password changes and token invalidation, tenant-scoped data access, claim workflows, audit, assignment and a basic Angular UI. Added the SQL application lock to serialize claim submission assignment and rowversion to detect stale claim edits.
- Integration testing exposed an audit insertion order bug and a stale-update status issue. Corrected the EF relationship and concurrency check and repeated the tests successfully. Added domain and UI tests and checked package vulnerability reports.
- Chose deterministic officer-ID tie-breaking for the initial least-workload implementation; round robin was discussed but not explicitly selected. Documented this and other remaining limitations in the README.
- The AI-generated implementation has not received an independent security review. CQRS/mediator is implemented only for claim submission; remaining endpoints still need refactoring. Production deployment, broader security testing and complete migration management remain future work. The candidate must review and understand the code before submission.
- Requested that test databases always be cleaned up and that subsequent enhancements or fixes use new commits. Updated the integration script to remove the database it creates in a finally block, and removed databases left by earlier test runs.
- Requested a security and tenant-isolation review. Changed endpoints to require authentication by default, reduced internal data in claimant responses, added no-store headers, and added negative-path isolation, role and token tests. Added dummy hash verification to reduce a login timing signal; documented that it does not eliminate all timing differences.
- Requested a more conventional, industry-oriented folder structure, specifically mentioning controllers under Application and models/DTOs under Domain. Discussed the distinction between an HTTP presentation project and the application/domain layers, and asked for the preferred location of controllers and DTOs before finalizing their placement.
- Agreed to controllers in the web project and DTOs outside Domain, with business entities in Domain/Models. Asked whether the project used proper CQRS and MediatR; the earlier project used a different library called Mediator and only the submission operation used it. Corrected that misunderstanding, replaced it with MediatR 12.5.0, and introduced controllers plus separate application commands and queries for authentication, claims, and tenant operations. Moved SQL/identity implementations to infrastructure and preserved the existing routes.
- Moved claim decision and assignment orchestration into an application handler behind an infrastructure persistence port, and added handler tests. Other handlers still delegate to coarse infrastructure services; workflow and authorization logic remain in those services. This is an incremental restructuring, not yet a fully clean repository-based CQRS implementation. More granular ports, remaining handler orchestration and independent review remain work to do.

## Application layer refactor — 27 November 2026

- Asked AI to finish the separation of application workflows from infrastructure. Replaced the broad claims operations service with read, claimant provisioning, submission transaction, and claim action ports; handlers now validate input, enforce roles and ownership, choose the least-loaded officer, and shape responses.
- Separated login and password-change orchestration from identity storage, password hashing, and JWT issuing. Added an optimistic check when changing a password so simultaneous changes cannot silently overwrite each other. Preserved the local JWT and tenant behavior.
- Added application handler tests for assignment, missing tenant fields, role restrictions, unknown-account verification and concurrent password changes. Continued to run API isolation checks against disposable SQL databases and clean up those databases.
- The architecture is still a prototype: database identities are shared, local identity and rate limiting require production hardening, and an independent security review and comprehensive concurrency tests are outstanding. Commands and queries share one database; this is not event sourcing or a separate read store.

## Demonstration readiness — 28 November 2026

- Asked AI what remained and requested continuation ahead of the 3:00 pm submission deadline. Prioritised a reliable demonstration and submission preparation.
- Found that signing out previously cleared the token but retained claim details, names, filters and notes in the Angular component. Updated sign-out and expired-session handling to clear that state, and disabled repeated UI actions during requests. Added focused frontend tests.
- Improved the demo flow by associating the one-time claimant password with its username, clearing it before another creation attempt, and resetting the claim form after submission. A failed list refresh after successful submission now reports that the claim was submitted, reducing confusion about retrying.
- Prepared a walkthrough guide covering setup, a realistic demo, architecture, evidence and limitations. The local development database contained no demo accounts; no accounts or passwords were created during this review.
- User reported that the README signing-key command failed in Windows PowerShell 5.1. Replaced it with a compatible cryptographic random-number generator pattern and clarified that the separate integration test script needs PowerShell 7.
- User reported that sign-in stayed on a disabled button even though the API returned HTTP 200. Reproduced a delayed response in a rendering test: the zoneless Angular UI was not notified after asynchronous state changes. Added change-detection notification in the shared request wrapper and regression tests for both success and failure rendering. Kept the user's separate angular.json edit untouched.
- User asked for a more complete interface with a navbar, Dashboard, Claimants, Settings and a third Admin role that creates officers and claimants. Initially suggested retaining officer claimant access; user explicitly corrected this: officers do not maintain claimants. Changed both navigation and server authorization so only Admin manages claimant accounts.
- Added admin bootstrapping and a versioned role migration, with existing accounts preserved. The migration was tested twice against a disposable database containing a pre-existing account, then a verified SQL Server backup was made before updating the development database. Existing officer accounts were preserved. Setup must be run by the user to reveal the one-time admin passwords.
- Updated the Angular interface with role-specific navigation and password settings. Checked the login layout in a browser; authenticated screens still need a hands-on browser check. No additional skill was installed; the Sites skill guided the local UI work.
- Verified the updated role boundaries with disposable SQL Server integration tests, including denial of officer claimant maintenance and tenant separation, and tested normal password changes. All 21 backend tests and 11 frontend tests passed; the test database was removed. The active user-run API kept the Debug output locked, so the checks used a separate Release build and the user must restart the API to load the changes.

## Kafka notification workflow — 28 November 2026

- User asked to implement Kafka for email or another asynchronous task. Chose a claim-submitted in-app notification because no email delivery provider or recipient email model is configured; no email is sent.
- Added a SQL transactional outbox, Kafka publisher, consumer with offset commits after processing, and an event-ID-deduplicated notification inbox scoped by tenant and claimant. Claim submissions continue to succeed with Kafka unavailable and leave pending outbox events for retry. The UI polls for claimant notifications while signed in.
- Downloaded the official Kafka 3.9.2 binary to the local development tools directory and verified its SHA-512 checksum. Used a disposable local broker and topic to test the full SQL → Kafka → notification path, including publishing a duplicate and verifying one notification. Separately tested submitting while Kafka was enabled but unavailable; the pending outbox row remained. Temporary topics, databases and broker test directories were removed.
- Added a versioned SQL migration and applied it to the local development database after a verified backup; existing officer accounts remained. The current running API must be restarted and Kafka explicitly enabled to use the feature. Local Kafka uses plaintext and is for demonstration only; production needs broker security, monitoring, retention and stronger recovery controls.
- During cleanup, deleting a test topic caused the local Windows Kafka broker to stop because it could not rename log files. The message-delivery and deduplication checks passed before this occurred; temporary broker data was removed. Documented this reliability limit and added consumer-group cleanup to the integration script. The local startup script was tested with Windows PowerShell 5.1 and temporary broker data, which was removed.
- Tested recovery with automatic topic creation disabled: the claim event remained pending while its topic was absent, then the publisher retried and the consumer recorded the notification after the topic was created. The same run verified duplicate-event suppression and claimant inbox isolation, then removed the SQL test database and Kafka consumer group and requested topic deletion; the disposable Windows broker's data directory was removed after its known topic-deletion shutdown.

## Reviewer setup and service launcher — 28 November 2026

- User requested one initial SQL file, a one-time prerequisite-aware setup, an application overview, and a simple interface to run and observe the backend, frontend and Kafka. Consolidated fresh installation into `database/001_initial.sql`, keeping older migrations under `database/migrations` for existing databases.
- Added `setup.ps1`, atomic creation of missing tenant admins, and a Windows launcher with service controls. Setup does not reset existing passwords; its separate visible console shows newly generated credentials once. `APPLICATION.md` describes the implemented features, architecture, security and limitations.
- Verified fresh setup and repeat runs with uniquely named disposable databases, including explicit admin reseeding without password changes. Verified API and frontend launcher scripts using isolated ports. Removed both test databases and their temporary project snapshots. Integration tests also verified the legacy migration path and removed their test database. GUI started without a script error, but its desktop was not accessible to this test session, so visual and button interactions remain unverified.
- User observed that checking prerequisites demanded a running Kafka broker. Corrected the check and setup: with Kafka selected they verify local Kafka files and a Java executable, while reporting broker port status separately without requiring it to be running. Checked the stopped-broker success path and missing-installation failure path; neither creates a database. Runtime compatibility and broker identity are not verified by this check.

This journal records the discussion so far. Continue adding requests, accepted suggestions, challenges, overrides, and reasons as development progresses; the user remains responsible for reviewing the submitted work.
