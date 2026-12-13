# Data model

**Status:** Draft conceptual model. See [ledger schema proposal](ledger-schema.md) for PostgreSQL tables and posting behavior.

## Candidate core entities

- **Tenant/Society** — canonical UUID is owned by Tenant Management. Accounting stores the same UUID as a local tenant root, plus authoritative profile, effective-dated address/contact collections, registration records, and one-to-one accounting settings (FY dates/lock, INR, cash basis, precision, commenced-FY comparison setting). Cross-database tenant/user UUID references are verified by service authorization/provisioning; they are not FKs.
- **EntityTypeMaster / RegistrationTypeMaster** — product-controlled lists of supported entity categories and legal registration kinds. These are reference tables, not PostgreSQL enums, so new categories can be introduced through reviewed data/configuration rather than schema migration.
- **User / PlatformRole / TenantMembership / AccessLevel** — authenticated identity, separate product-company platform-admin role, tenant membership, provisioning state, Read-only/Write access level, and Tenant Admin profile-management permission.
- **CommitteeMember / Appointment** — person/contact details separated from one or more effective-dated appointments; role/designation and term dates.
- **DesignationMaster / DesignationRuleVersion** — controlled designation codes and versioned, effective-dated rules by jurisdiction/entity class. Appointments reference a master designation key, never free text or a database-native enum; rules can drive validation and report behavior.
- **Trustee / TrusteeAppointment** — distinct effective-dated legal trustee records for report signatories and IX-D metadata; do not assume committee members are trustees.
- **AccountingPeriod** — tenant-scoped period, open/closed state, close metadata.
- **OpeningBalanceSetup** — onboarding as-of date, required-account completion state, balanced opening journal reference, and completing Write user/time. Normal posting is blocked until this setup is complete.
- **AnnualBudget** — versioned probable receipts/disbursements by period, entity classification, approval/submission state, filing evidence, and applicable threshold-rule version.
- **Account** — tenant or template chart account, code, name, type, parent, active dates.
- **TransactionTypeMaster / TenantTransactionAccountDefault** — controlled `INCOME`, `EXPENSE`, and `TRANSFER` types; tenant-level suggested accounts by type/line role, overrideable during capture.
- **JournalEntry / JournalLine** — effective date, period, controlled transaction-type and source-kind references, controlled status, description, opaque creator/poster user UUIDs, and balanced debit/credit lines. The journal header classifies captured events; posted lines are the authoritative report source.
- **EvidenceDocument** — persistent tenant-scoped object reference, checksum, media type, opaque uploader UUID, upload date, links to drafts/transactions, extraction status, and retention state. Access is uploader or Tenant Admin only.
- **UploadBatch / ImportBatchRow** — one queued spreadsheet upload with durable aggregate progress/control totals and per-source-row normalized data, validation outcome/error, and accepted journal link. Queue processing state is retained in Accounting; worker/API contracts enforce tenant and actor UUIDs. Evidence documents are separate from spreadsheet batches.
- **BankAccount / Statement / Reconciliation** — separate bank books and later reconciliation workpapers; automatic matching remains deferred.
- **FixedDeposit / InvestmentRecord** — principal/instrument, institution, dates, terms, Section 35 review status and evidence; details require legal/accountant validation.
- **PropertyRecord / PropertyEvent** — asset/property register and alienation history, order references, and evidence.
- **TaxFilingMetadata** — trust tax PAN/registrations, 12AB/80G supplementary status, previous-year acknowledgements, and restricted trustee PANs for IX-D.
- **Receipt** — controlled receipt number, issue/cancel state, payer, amount, linked income entry.
- **ReportTemplate / TemplateVersion** — jurisdiction, entity/report type, effective years, editable layout/labels/row order, validation status, publisher, and immutable published versions. Statutory calculations and account mappings are controlled separately.
- **ReportRun** — report type, period/as-of date, source ledger version, mapping/template version, current/previous comparative periods, output references, selected signatories, CA Membership No./UDIN, status, reviewer metadata.
- **Operational diagnostics** — structured logs/metrics/traces with tenant and correlation IDs, redaction and restricted access. A durable business AuditEvent subsystem is deferred from V1.
- **AssistanceDraft** — tenant-scoped input/evidence references, extracted fields, confidence/uncertainty, model/rules versions, user edits, disposition, and tenant-isolated conversation/retrieval references.

## Modeling principles

- Enforce tenant ownership in every relevant query, object access, background job, cache, and AI retrieval/write path; do not rely on UI filtering.
- Use PostgreSQL Row-Level Security on tenant-owned tables as defense in depth, alongside API authorization. Set the tenant context transaction-locally after authorization and make missing context deny access. Define command-specific policies, including `WITH CHECK` for inserted/updated rows, and consider `FORCE ROW LEVEL SECURITY` for protected tables.
- Run the application with a restricted database role that is not a table owner, superuser, or `BYPASSRLS` role; keep migration credentials separate.
- Persist uploaded evidence and govern source files and derived AI artifacts under tenant-scoped access and retention rules.
- Never reuse tenant-specific AI context, conversation state, or retrieved content across tenants.
- Store money as `numeric(18,4)` with an explicit currency. Tenant precision is configurable to 2 decimals (default) or 4 decimals; validate each amount against that setting.
- Preserve posted journal history; correct through controlled reversal/adjustment rather than silent mutation.
- Keep committee appointments effective-dated and preserve prior values.
- Link every posted entry to its origin (manual, receipt, document, import, adjustment) and supporting evidence where available.
- Reports must identify their as-of date, period, ledger state, and template version.
- Include tenant identity in relevant unique keys and foreign-key relationships so one tenant cannot reference another tenant records; use database constraints and transactional posting to prevent unbalanced or cross-tenant entries.

## Open questions

- Can one individual belong to more than one society? Likely yes; confirm privacy and identity model.
- Which records need immutable/versioned history, and what are retention requirements?
- Are multiple currencies ever needed, or is INR the only supported currency?
- Does a committee person need a login, or is this report-only contact information?

## V1 boundary

V1 migrations should include only tenant management/access, core profile and setup, contacts/addresses/registrations, chart and transaction defaults, opening journal, transactions/ledger, private evidence, queued import batch/row state, and Income & Expense/Balance Sheet reporting. Statutory schedules, annual budgets, investment/property legal registers, tax filing metadata, committee/trustee appointment rules, formal audit events, receipt numbering, and accrual/hybrid accounting remain later-phase concepts. See the [two-database ERD](entity-relationship.md) for the V1 diagrams and the separate future-scope list.











