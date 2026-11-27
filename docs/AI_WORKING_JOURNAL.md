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

This journal records the discussion so far. Continue adding requests, accepted suggestions, challenges, overrides, and reasons as development progresses; the user remains responsible for reviewing the submitted work.
