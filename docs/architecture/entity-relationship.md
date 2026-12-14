# Entity relationship diagrams

**Status:** V1 logical model for review; not a migration schema. This document shows two independent PostgreSQL databases. The diagrams intentionally contain no cross-database foreign keys.

> **Implementation note (Phase 1A):** The logical diagrams below include planned tables. The current Tenant Management API implements Product Admin tenant provisioning, invitations, and subject-keyed memberships; the Accounting API implements tenant roots and the core profile/address/contact/registration tables shown in [its profile schema](../../src/Society.Api/accounting-schema.sql). Identity lifecycle automation, invitation delivery, and outbox consumption remain follow-up work.

## Phase 1A Tenant Management schema

This is the current API bootstrap schema, not the complete target Control Plane model. Master values use numeric keys and local foreign keys; the API maps their codes to readable JSON values. Product Admin authorization uses the Keycloak subject as an opaque external identity key.

~~~mermaid
erDiagram
    TENANT_ENTITY_TYPES ||--o{ TENANTS : classifies
    TENANT_STATUSES ||--o{ TENANTS : controls
    TENANT_PROVISIONING_STATES ||--o{ TENANTS : tracks
    TENANTS ||--o{ TENANT_INVITATIONS : invites
    TENANT_ACCESS_LEVELS ||--o{ TENANT_INVITATIONS : grants
    INVITATION_STATUSES ||--o{ TENANT_INVITATIONS : tracks
    TENANTS ||--o{ TENANT_MEMBERSHIPS : grants
    TENANT_ACCESS_LEVELS ||--o{ TENANT_MEMBERSHIPS : grants
    MEMBERSHIP_STATUSES ||--o{ TENANT_MEMBERSHIPS : governs
    TENANTS ||--o{ PROVISIONING_OUTBOX : queues
    PROVISIONING_EVENT_TYPES ||--o{ PROVISIONING_OUTBOX : identifies

    PRODUCT_ADMIN_ASSIGNMENTS {
        text identity_subject PK
        timestamptz created_at
        boolean is_enabled
    }
    TENANTS {
        uuid tenant_id PK
        varchar name
        smallint entity_type_id FK
        smallint tenant_status_id FK
        timestamptz created_at
        text created_by_subject
        varchar initial_admin_email
        smallint accounting_provisioning_state FK
    }
    TENANT_ENTITY_TYPES {
        smallint entity_type_id PK
        text code UK
        text display_name
    }
    TENANT_STATUSES {
        smallint tenant_status_id PK
        text code UK
        text display_name
    }
    TENANT_PROVISIONING_STATES {
        smallint provisioning_state_id PK
        text code UK
        text display_name
    }
    TENANT_ACCESS_LEVELS {
        smallint access_level_id PK
        text code UK
        text display_name
    }
    INVITATION_STATUSES {
        smallint invitation_status_id PK
        text code UK
        text display_name
    }
    MEMBERSHIP_STATUSES {
        smallint membership_status_id PK
        text code UK
        text display_name
        boolean grants_access
    }
    TENANT_INVITATIONS {
        uuid invitation_id PK
        uuid tenant_id FK
        varchar email
        smallint access_level_id FK
        boolean tenant_admin
        smallint invitation_state FK
        timestamptz created_at
        text created_by_subject
        text accepted_by_subject
        timestamptz accepted_at
    }
    TENANT_MEMBERSHIPS {
        uuid tenant_id PK,FK
        text identity_subject PK
        varchar email
        smallint access_level_id FK
        boolean tenant_admin
        smallint membership_status_id FK
        timestamptz created_at
        timestamptz updated_at
        timestamptz disabled_at
        text disabled_by_subject
    }
    PROVISIONING_EVENT_TYPES {
        smallint event_type_id PK
        text code UK
    }
    PROVISIONING_OUTBOX {
        uuid message_id PK
        uuid tenant_id FK
        smallint event_type FK
        timestamptz created_at
        timestamptz dispatched_at
    }
~~~

Tenant creation inserts a pending tenant, initial Write + Tenant Admin invitation record, and Accounting-provisioning outbox message in one Control Plane transaction. Tenant Admins can create additional local invitation records, change member access, and deactivate or reactivate memberships; invitation email is not sent. The outbox is not consumed yet, so Accounting provisioning is still deferred until profile setup.

## Boundary and cross-database integrity

Tenant Management owns the canonical `tenant_id` UUID and user identity UUIDs. During provisioning, the same `tenant_id` is seeded as a local tenant-root row in Accounting. Accounting records the UUIDs of tenant/user principals when needed, but these are **opaque UUID references**, not foreign keys to Tenant Management. The same applies to `created_by`, `posted_by`, `uploaded_by`, `requested_by`, and similar actor columns. Tenant Management and Accounting services enforce that the caller is authenticated, has active membership in that tenant, and has the required Read-only/Write/Tenant Admin permission before a command or query is accepted. Provisioning and reconciliation services verify that the canonical tenant UUID exists in both stores. There is no cross-database transaction or PostgreSQL FK.

Within each database, use normal local foreign keys. Accounting tenant-owned relationships should use `(tenant_id, row_id)` composite keys and foreign keys, and PostgreSQL RLS is defense in depth. Accounting's API sets the authorized tenant context transaction-locally. Product Admin has no credentials for the Accounting database. See [database responsibility and provisioning guidance](../decisions/0008-control-plane-and-accounting-databases.md).

## 1. Tenant Management database

Owns Product Admin tenant provisioning/lifecycle, identity references, memberships, invitations, and authorization. It stores only a minimal tenant directory projection; authoritative profile/contact/registration/settings live in Accounting.

~~~mermaid
erDiagram
    TENANT ||--o{ TENANT_MEMBERSHIP : grants
    USER_IDENTITY ||--o{ TENANT_MEMBERSHIP : joins
    ACCESS_LEVEL_MASTER ||--o{ TENANT_MEMBERSHIP : controls
    MEMBERSHIP_STATUS ||--o{ TENANT_MEMBERSHIP : governs
    TENANT_STATUS ||--o{ TENANT : governs
    ENTITY_TYPE_MASTER ||--o{ TENANT : classifies
    IDENTITY_STATUS ||--o{ USER_IDENTITY : governs
    USER_IDENTITY ||--o{ PLATFORM_ROLE_ASSIGNMENT : holds
    PLATFORM_ROLE_MASTER ||--o{ PLATFORM_ROLE_ASSIGNMENT : grants
    TENANT ||--o{ TENANT_INVITATION : invites
    ACCESS_LEVEL_MASTER ||--o{ TENANT_INVITATION : assigns
    INVITATION_STATUS ||--o{ TENANT_INVITATION : governs
    USER_IDENTITY o|--o{ TENANT_INVITATION : accepts
    TENANT ||--o{ TENANT_PROVISIONING_OPERATION : provisions
    PROVISIONING_STATUS ||--o{ TENANT_PROVISIONING_OPERATION : governs

    TENANT {
        uuid tenant_id PK
        string directory_name
        uuid entity_type_id FK
        uuid status_id FK
        timestamptz created_at
        timestamptz disabled_at
    }
    ENTITY_TYPE_MASTER {
        uuid entity_type_id PK
        string code UK
        string display_name
        boolean is_active
    }
    TENANT_STATUS {
        uuid status_id PK
        string code UK
        string display_name
        boolean grants_access
    }
    IDENTITY_STATUS {
        uuid status_id PK
        string code UK
        string display_name
        boolean is_login_allowed
    }
    USER_IDENTITY {
        uuid user_id PK
        string identity_provider_subject UK
        uuid status_id FK
        timestamptz created_at
    }
    IDENTITY_STATUS {
        uuid status_id PK
        string code UK
        string display_name
        boolean is_login_allowed
    }
    TENANT_MEMBERSHIP {
        uuid tenant_id PK,FK
        uuid user_id PK,FK
        uuid access_level_id FK
        boolean is_tenant_admin
        uuid status_id FK
    }
    ACCESS_LEVEL_MASTER {
        uuid access_level_id PK
        string code UK
        string display_name
        boolean is_active
    }
    MEMBERSHIP_STATUS {
        uuid status_id PK
        string code UK
        string display_name
        boolean grants_access
    }
    PLATFORM_ROLE_ASSIGNMENT {
        uuid user_id PK,FK
        uuid platform_role_id PK,FK
    }
    PLATFORM_ROLE_MASTER {
        uuid platform_role_id PK
        string code UK
        string display_name
        boolean is_active
    }
    TENANT_INVITATION {
        uuid tenant_id PK,FK
        uuid invitation_id PK
        string email
        uuid access_level_id FK
        boolean is_tenant_admin
        uuid accepted_by_user_id
        uuid status_id FK
        timestamptz expires_at
    }
    INVITATION_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    TENANT_PROVISIONING_OPERATION {
        uuid operation_id PK
        uuid tenant_id FK
        uuid status_id FK
        string correlation_id
        timestamptz created_at
        timestamptz completed_at
    }
    PROVISIONING_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
~~~

`TENANT_PROVISIONING_OPERATION.tenant_id` is local to this database. The provisioning workflow calls Accounting with the same UUID and records completion/failure; it does not rely on a distributed transaction. `USER_IDENTITY` stores the identity-provider subject and authorization metadata, not a password. The identity provider is the authentication authority. Membership `access_level_id` is Read-only or Write; `is_tenant_admin` grants the additional profile/user/signatory/period administration capability.

## 2. Accounting database

Owns authoritative tenant profile, contacts/addresses, registrations and accounting settings, chart and transaction configuration, opening journal, transactions/ledger, private document metadata, import batches/rows, and the two V1 reports. All diagram FKs below are local to Accounting unless explicitly identified as an opaque cross-database UUID.

~~~mermaid
erDiagram
    ACCOUNTING_TENANT ||--|| TENANT_PROFILE : has
    ACCOUNTING_TENANT ||--|| TENANT_ACCOUNTING_SETTINGS : configures
    ACCOUNTING_TENANT_STATUS ||--o{ ACCOUNTING_TENANT : governs
    ACCOUNTING_ENTITY_TYPE_MASTER ||--o{ TENANT_PROFILE : classifies
    ACCOUNTING_TENANT ||--o{ TENANT_ADDRESS : has
    ACCOUNTING_TENANT ||--o{ TENANT_CONTACT : has
    ACCOUNTING_TENANT ||--o{ TENANT_REGISTRATION : records
    REGISTRATION_TYPE_MASTER ||--o{ TENANT_REGISTRATION : identifies
    EVIDENCE_DOCUMENT o|--o{ TENANT_REGISTRATION : evidenced_by
    ACCOUNTING_TENANT ||--o{ ACCOUNTING_PERIOD : defines
    ACCOUNTING_PERIOD_STATUS ||--o{ ACCOUNTING_PERIOD : governs
    ACCOUNTING_TENANT ||--o{ ACCOUNT : owns
    ACCOUNT o|--o{ ACCOUNT : parent_of
    ACCOUNTING_TENANT ||--o{ TENANT_TRANSACTION_ACCOUNT_DEFAULT : configures
    TRANSACTION_TYPE_MASTER ||--o{ TENANT_TRANSACTION_ACCOUNT_DEFAULT : defaults_for
    ACCOUNT ||--o{ TENANT_TRANSACTION_ACCOUNT_DEFAULT : default_account
    TRANSACTION_TYPE_MASTER ||--o{ JOURNAL_ENTRY : classifies
    JOURNAL_SOURCE_KIND ||--o{ JOURNAL_ENTRY : identifies_origin
    JOURNAL_ENTRY_STATUS ||--o{ JOURNAL_ENTRY : governs
    ACCOUNTING_PERIOD ||--o{ JOURNAL_ENTRY : contains
    OPENING_BALANCE_SETUP o|--o| JOURNAL_ENTRY : recorded_as
    JOURNAL_ENTRY ||--|{ JOURNAL_LINE : posts
    ACCOUNT ||--o{ JOURNAL_LINE : receives
    JOURNAL_ENTRY o|--o{ JOURNAL_ENTRY : reverses
    JOURNAL_ENTRY ||--o{ JOURNAL_ENTRY_DOCUMENT : supported_by
    EVIDENCE_DOCUMENT ||--o{ JOURNAL_ENTRY_DOCUMENT : attached_as
    DOCUMENT_SCAN_STATUS ||--o{ EVIDENCE_DOCUMENT : governs
    ACCOUNTING_TENANT ||--o{ UPLOAD_BATCH : receives
    UPLOAD_BATCH ||--o{ UPLOAD_OUTBOX_MESSAGE : schedules
    OUTBOX_MESSAGE_STATUS ||--o{ UPLOAD_OUTBOX_MESSAGE : governs
    UPLOAD_BATCH ||--o{ IMPORT_BATCH_ROW : contains
    UPLOAD_BATCH ||--o{ JOURNAL_ENTRY : imports
    IMPORT_BATCH_ROW o|--o| JOURNAL_ENTRY : creates
    UPLOAD_BATCH_STATUS ||--o{ UPLOAD_BATCH : governs
    IMPORT_ROW_STATUS ||--o{ IMPORT_BATCH_ROW : governs
    JOURNAL_ENTRY ||--o{ ENTRY_ASSISTANCE_DRAFT : proposed_from
    EVIDENCE_DOCUMENT o|--o{ ENTRY_ASSISTANCE_DRAFT : informs
    ACCOUNTING_TENANT ||--o{ ACCOUNT_REPORT_MAPPING : maps
    ACCOUNT ||--o{ ACCOUNT_REPORT_MAPPING : classified_by
    ACCOUNTING_PERIOD o|--o{ REPORT_RUN : covers
    ACCOUNTING_TENANT ||--o{ REPORT_RUN : generates
    REPORT_RUN_STATUS ||--o{ REPORT_RUN : governs

    ACCOUNTING_TENANT {
        uuid tenant_id PK "Canonical UUID from Tenant Management; service-verified"
        uuid lifecycle_status_id FK
        timestamptz provisioned_at
    }
    ACCOUNTING_TENANT_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    ACCOUNTING_ENTITY_TYPE_MASTER {
        uuid entity_type_id PK
        string code UK
        string display_name
        boolean is_active
    }
    TENANT_PROFILE {
        uuid tenant_id PK,FK
        string legal_name
        uuid entity_type_id FK
        string jurisdiction_code
    }
    TENANT_ADDRESS {
        uuid tenant_id PK,FK
        uuid address_id PK
        string address_kind
        string address_lines
        string city
        string district
        string state_code
        string postal_code
        date effective_from
        date effective_to
    }
    TENANT_CONTACT {
        uuid tenant_id PK,FK
        uuid contact_id PK
        string contact_kind
        string name
        string email
        string phone
        date effective_from
        date effective_to
    }
    TENANT_REGISTRATION {
        uuid tenant_id PK,FK
        uuid registration_id PK
        uuid registration_type_id FK
        string registration_number
        string registering_authority
        date registered_on
        uuid evidence_document_id FK
    }
    REGISTRATION_TYPE_MASTER {
        uuid registration_type_id PK
        string code UK
        string display_name
        boolean is_active
    }
    TENANT_ACCOUNTING_SETTINGS {
        uuid tenant_id PK,FK
        date financial_year_start
        date financial_year_end
        boolean financial_year_locked
        smallint amount_decimal_places
        string currency_code
        string accounting_basis_code
        boolean commenced_in_current_fy
        date commenced_financial_year_start
    }
    ACCOUNTING_PERIOD {
        uuid tenant_id PK,FK
        uuid period_id PK
        date start_date
        date end_date
        uuid status_id FK
        uuid closed_by_user_id "Opaque Tenant Management user UUID"
        timestamptz closed_at
    }
    ACCOUNTING_PERIOD_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    ACCOUNT {
        uuid tenant_id PK,FK
        uuid account_id PK
        uuid parent_account_id FK
        string code
        string name
        string account_type_code
        string normal_balance_code
        boolean is_postable
    }
    TRANSACTION_TYPE_MASTER {
        uuid transaction_type_id PK
        string code UK "INCOME, EXPENSE, TRANSFER"
        string display_name
        boolean requires_external_account
        boolean is_active
    }
    TENANT_TRANSACTION_ACCOUNT_DEFAULT {
        uuid tenant_id PK,FK
        uuid transaction_type_id PK,FK
        smallint line_role PK
        uuid account_id FK
    }
    JOURNAL_ENTRY {
        uuid tenant_id PK,FK
        uuid entry_id PK
        uuid period_id FK
        uuid transaction_type_id FK
        uuid source_kind_id FK
        uuid status_id FK
        uuid created_by_user_id "Opaque Tenant Management user UUID"
        uuid posted_by_user_id "Opaque Tenant Management user UUID"
        uuid import_batch_id FK
        uuid reversal_of_entry_id FK
        date transaction_date
        string description
    }
    JOURNAL_LINE {
        uuid tenant_id PK,FK
        uuid entry_id PK,FK
        smallint line_number PK
        uuid account_id FK
        numeric debit_amount
        numeric credit_amount
    }
    JOURNAL_SOURCE_KIND {
        uuid source_kind_id PK
        string code UK
        string display_name
    }
    JOURNAL_ENTRY_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    OPENING_BALANCE_SETUP {
        uuid tenant_id PK,FK
        uuid setup_id PK
        uuid journal_entry_id FK
        uuid completed_by_user_id "Opaque Tenant Management user UUID"
        timestamptz completed_at
    }
    EVIDENCE_DOCUMENT {
        uuid tenant_id PK,FK
        uuid document_id PK
        uuid uploaded_by_user_id "Opaque Tenant Management user UUID"
        string opaque_object_key
        string original_filename
        string media_type
        bigint byte_size
        string checksum
        uuid scan_status_id FK
        date retain_until
    }
    JOURNAL_ENTRY_DOCUMENT {
        uuid tenant_id PK,FK
        uuid entry_id PK,FK
        uuid document_id PK,FK
        string evidence_role
    }
    DOCUMENT_SCAN_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    UPLOAD_BATCH {
        uuid tenant_id PK,FK
        uuid upload_batch_id PK
        uuid period_id FK
        uuid uploaded_by_user_id "Opaque Tenant Management user UUID"
        uuid confirmed_by_user_id "Opaque Tenant Management user UUID"
        string upload_kind
        string source_filename
        string source_template_version
        string source_object_key
        uuid status_id FK
        int total_rows
        int accepted_rows
        int rejected_rows
        numeric source_debit_total
        numeric source_credit_total
        date retain_until
        timestamptz submitted_at
        timestamptz completed_at
    }
    UPLOAD_BATCH_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    UPLOAD_OUTBOX_MESSAGE {
        uuid tenant_id PK,FK
        uuid message_id PK
        uuid upload_batch_id FK
        uuid status_id FK
        timestamptz created_at
        timestamptz dispatched_at
    }
    OUTBOX_MESSAGE_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    IMPORT_BATCH_ROW {
        uuid tenant_id PK,FK
        uuid upload_batch_id PK,FK
        int source_row_number PK
        string source_record_reference
        jsonb normalized_payload
        uuid status_id FK
        string validation_error_code
        string validation_error_detail
        uuid journal_entry_id
    }
    IMPORT_ROW_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    ENTRY_ASSISTANCE_DRAFT {
        uuid tenant_id PK,FK
        uuid assistance_id PK
        uuid entry_id FK
        uuid document_id FK
        string model_name_version
        jsonb proposed_fields
        jsonb uncertainty_flags
        uuid reviewed_by_user_id "Opaque Tenant Management user UUID"
    }
    ACCOUNT_REPORT_MAPPING {
        uuid tenant_id PK,FK
        uuid account_id PK,FK
        string report_code PK "INCOME_EXPENSE or BALANCE_SHEET"
        string report_row_code
        int mapping_version
    }
    REPORT_RUN {
        uuid tenant_id PK,FK
        uuid report_run_id PK
        uuid period_id FK
        string report_code
        bigint ledger_cutoff_sequence
        uuid requested_by_user_id "Opaque Tenant Management user UUID"
        uuid status_id FK
    }
    REPORT_RUN_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
~~~

### Accounting-model rules

- `TRANSACTION_TYPE_MASTER` is product-controlled data seeded with `INCOME`, `EXPENSE`, and `TRANSFER`. It is referenced by every captured `JOURNAL_ENTRY` and by `TENANT_TRANSACTION_ACCOUNT_DEFAULT`. Tenant defaults map transaction type and line role (for example, receiving/paying account) to an account. Users may override defaults while entering a transaction; the Accounting service validates the selected accounts and writes balanced lines.
- The journal entry is the transaction header: it stores transaction date, controlled type, description, origin and workflow state. The journal lines store all debits/credits, including splits. Reports classify posted lines by account/report mapping and use transaction type to support transaction lists and workflow filters. Do not derive accounting totals from a user-entered header amount.
- Opening balances are one balanced opening journal at the configured FY start. Amounts may be omitted for unused accounts; a transaction cannot post until opening setup is complete. FY defaults to 1 April–31 March and is configured/locked during setup; an ordinary change is disallowed after a transaction is booked. Cash basis is V1; amount precision is 2 by default or 4 decimals.
- `TENANT_ADDRESS` and `TENANT_CONTACT` are effective-dated, tenant-owned collections, allowing registered, correspondence, and other contact/address kinds without nullable columns multiplying on the profile. Registration types are seeded with Maharashtra Society, Maharashtra Public Trust, and Maharashtra Private Trust. Registration evidence links to private `EVIDENCE_DOCUMENT` metadata.
- `UPLOAD_BATCH` represents one spreadsheet upload and processing job, not an individual accounting transaction. It owns queue lifecycle, aggregate row counts/control totals, original private source file, and uploader/confirmation actor UUIDs. `IMPORT_BATCH_ROW` preserves each source row, validation outcome/error, and the created journal entry if accepted. Invalid rows can be displayed/exported and corrected/reuploaded. Valid rows may be accepted independently. Queue retries must be idempotent within a batch/row; duplicate detection across separately uploaded batches is out of V1 scope.
- Evidence uploaded to support an individual receipt/bill is a document, not an import batch. It is private to its tenant and readable only by the uploader and Tenant Admin. V1 accepts PDF, Word, Excel, PNG, and JPG up to 2 MB, retained until one year after the FY. AI processing creates only a tenant-scoped draft and cannot create accounts or post entries.
- Every `*_by_user_id` and any other principal UUID shown as opaque is cross-database. Accounting verifies it via an authenticated service request/authorization context; never add an FK to Tenant Management. Do not trust the actor or tenant UUID supplied solely by a client or queue payload.

## V1 scope versus later model

The two diagrams above contain V1 data only. V1 includes tenant provisioning/access, tenant profile/setup, controlled chart and transaction defaults, opening journal, manual and AI-assisted income/expense/transfer capture, private evidence, queued imports and row results, posted ledger, and basic Income & Expense and Balance Sheet reporting.

Keep the following in a separate future-model appendix or add them only when their phase is approved: statutory Schedules VII-A, VIII, IX and IX-A through IX-D; statutory thresholds and Rule 19 diagnostics; annual budgets; Section 22 change reports; detailed trustee/committee appointment and designation rules; investment/Section 35 and property/Section 36 registers; tax-filing metadata; receipt issuance/numbering; statutory signatory snapshots; formal durable business audit events; accrual/hybrid accounting, depreciation and bank reconciliation. These must not be mistaken for V1 migrations. Operational diagnostic logs/traces are required for troubleshooting, with tenant context, correlation IDs, redaction and restricted access; they are distinct from a durable accounting audit-event subsystem.

## How to read the diagrams

`PK` is a primary key, `FK` is a same-database foreign key, and `UK` is unique. Cross-database references are labeled “Opaque ... UUID” and intentionally have no `FK` marker. Every Accounting entity belongs to the local `ACCOUNTING_TENANT` root. The local root's UUID must exactly equal Tenant Management's canonical tenant UUID, verified by the provisioning/reconciliation workflow.

### V1 transaction flow

1. Tenant Management authenticates the user and checks active tenant membership and permission. It passes the authorized tenant and user UUID context to Accounting through a service contract.
2. A user selects a transaction type from the controlled master. The UI loads tenant-configured default accounts; the user may override accounts and split allocations.
3. Accounting saves a draft journal header and its lines. For posting, it validates period, completed opening setup, same-tenant postable accounts, configured precision, and equal total debits/credits in one database transaction.
4. For AI capture, private evidence is associated with the tenant. Model output is an untrusted draft suggestion resolved only against this tenant's active chart. A Write user must review and post it; no cross-tenant context or accounts can be used.
5. For imports, a queued worker processes the persisted `UPLOAD_BATCH`, records row-level accepted/rejected results, and calls Accounting's posting contract for accepted rows. SignalR/WebSocket may notify the UI, while durable state remains in Accounting.
6. Income & Expense and Balance Sheet reports aggregate posted lines using versioned account mappings and show previous-year values only when prior-year data exists (otherwise Unavailable, or Not Applicable for an entity commenced in that FY).
