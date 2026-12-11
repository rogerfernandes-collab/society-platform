# Entity relationship diagram

**Status:** Draft logical ERD for review, not a migration schema.

All tenant-owned entities carry tenant_id. Use tenant-aware composite primary/foreign keys as well as PostgreSQL RLS. Identity records are global; a membership grants tenant access. Product-company roles are separate from tenant access.

This is a combined logical ERD across two physical PostgreSQL databases. `USER_IDENTITY`, `TENANT_MEMBERSHIP`, `PLATFORM_ROLE_ASSIGNMENT`, and tenant lifecycle/provisioning records belong to the **Control Plane** database. The tenant's accounting profile, chart, periods, opening journal, ledger, evidence metadata, imports, reports, and accounting configuration belong to the **Accounting** database. The Control Plane owns the canonical tenant UUID; use that value in Accounting rows, but do not model cross-database foreign keys. The identity provider owns credentials; application databases store subject references and authorization data only. See [database responsibility and provisioning guidance](design-review.md).

Integrity rule: Control Plane `TENANT.tenant_id` is the canonical UUID. Provision the identical UUID into Accounting `TENANT.tenant_id`. Foreign keys from memberships to tenants are local to Control Plane; foreign keys from accounting rows to the tenant root and peer accounting rows are local to Accounting and include `tenant_id`. The API authorizes the membership before accounting access. A provisioning state machine and reconciliation process detect/retry a tenant that exists in only one database. Cross-database referential integrity is application-enforced, not database-FK-enforced.

## Core ledger, security, reporting

~~~mermaid
erDiagram
    TENANT ||--o{ TENANT_MEMBERSHIP : grants
    ACCESS_LEVEL_MASTER ||--o{ TENANT_MEMBERSHIP : controls
    USER_IDENTITY ||--o{ TENANT_MEMBERSHIP : joins
    PLATFORM_ROLE_MASTER ||--o{ PLATFORM_ROLE_ASSIGNMENT : grants
    USER_IDENTITY ||--o{ PLATFORM_ROLE_ASSIGNMENT : holds
    ENTITY_TYPE_MASTER ||--o{ TENANT : classifies
    TENANT ||--o{ TENANT_REGISTRATION : has
    REGISTRATION_TYPE_MASTER ||--o{ TENANT_REGISTRATION : identifies
    REGISTRATION_STATUS ||--o{ TENANT_REGISTRATION : governs
    TENANT_STATUS ||--o{ TENANT : governs
    IDENTITY_STATUS ||--o{ USER_IDENTITY : governs
    MEMBERSHIP_STATUS ||--o{ TENANT_MEMBERSHIP : governs
    ACCOUNTING_PERIOD_STATUS ||--o{ ACCOUNTING_PERIOD : governs
    JOURNAL_ENTRY_STATUS ||--o{ JOURNAL_ENTRY : governs
    DOCUMENT_SCAN_STATUS ||--o{ EVIDENCE_DOCUMENT : governs
    REPORT_MAPPING_STATUS ||--o{ REPORT_MAPPING_VERSION : governs
    TEMPLATE_VERSION_STATUS ||--o{ REPORT_TEMPLATE_VERSION : governs
    REPORT_RUN_STATUS ||--o{ REPORT_RUN : governs
    ANNUAL_BUDGET_STATUS ||--o{ ANNUAL_BUDGET : governs
    TAX_REGISTRATION_STATUS ||--o{ TAX_FILING_METADATA : governs
    OPENING_BALANCE_SETUP_STATUS ||--o{ OPENING_BALANCE_SETUP : governs
    TENANT ||--o{ ACCOUNTING_PERIOD : defines
    TENANT ||--o{ OPENING_BALANCE_SETUP : initializes
    TENANT ||--o{ ACCOUNT : owns
    ACCOUNT o|--o{ ACCOUNT : parent_of
    ACCOUNTING_PERIOD ||--o{ JOURNAL_ENTRY : contains
    OPENING_BALANCE_SETUP o|--o| JOURNAL_ENTRY : recorded_as
    USER_IDENTITY o|--o{ JOURNAL_ENTRY : creates
    USER_IDENTITY o|--o{ JOURNAL_ENTRY : posts
    JOURNAL_ENTRY ||--|{ JOURNAL_LINE : posts
    JOURNAL_SOURCE_KIND ||--o{ JOURNAL_ENTRY : classifies_origin
    ACCOUNT ||--o{ JOURNAL_LINE : receives
    JOURNAL_ENTRY o|--o{ JOURNAL_ENTRY : reverses
    JOURNAL_ENTRY ||--o{ JOURNAL_ENTRY_DOCUMENT : supported_by
    EVIDENCE_DOCUMENT ||--o{ JOURNAL_ENTRY_DOCUMENT : attached_as
    JOURNAL_LINE ||--o{ JOURNAL_LINE_CLASSIFICATION : classified_by
    TENANT ||--o{ BANK_ACCOUNT : configures
    ACCOUNT ||--o| BANK_ACCOUNT : maps_to
    TENANT ||--o{ REPORT_MAPPING_VERSION : approves
    REPORT_MAPPING_VERSION ||--o{ ACCOUNT_REPORT_MAPPING : contains
    ACCOUNT ||--o{ ACCOUNT_REPORT_MAPPING : maps_from
    REPORT_TEMPLATE ||--o{ REPORT_TEMPLATE_VERSION : versions
    TENANT o|--o{ REPORT_TEMPLATE : overrides
    TENANT ||--o{ REPORT_RUN : generates
    ACCOUNTING_PERIOD o|--o{ REPORT_RUN : covers
    REPORT_TEMPLATE_VERSION ||--o{ REPORT_RUN : renders
    REPORT_MAPPING_VERSION o|--o{ REPORT_RUN : maps
    REPORT_RUN ||--o{ REPORT_RUN_SIGNATORY : records
    TRUSTEE_APPOINTMENT o|--o{ REPORT_RUN_SIGNATORY : selected_for
    USER_IDENTITY o|--o{ REPORT_RUN : requested_by
    TENANT ||--o{ AUDIT_EVENT : records
    USER_IDENTITY o|--o{ AUDIT_EVENT : performed
    TENANT ||--o{ OUTBOX_MESSAGE : dispatches
    TENANT ||--o{ ANNUAL_BUDGET : prepares
    ACCOUNTING_PERIOD ||--o{ ANNUAL_BUDGET : budgets
    ANNUAL_BUDGET ||--|{ BUDGET_LINE : contains
    ACCOUNT o|--o{ BUDGET_LINE : classifies
    TENANT ||--o{ HISTORICAL_IMPORT_BATCH : imports
    ACCOUNTING_PERIOD ||--o{ HISTORICAL_IMPORT_BATCH : covers
    HISTORICAL_IMPORT_BATCH ||--o{ JOURNAL_ENTRY : imports
    TENANT ||--o{ TAX_FILING_METADATA : maintains

    TENANT {
        uuid tenant_id PK
        string legal_name
        uuid entity_type_id FK
        string jurisdiction_code
        uuid status_id FK
        smallint amount_decimal_places
        boolean commenced_in_current_fy
    }
    ENTITY_TYPE_MASTER {
        uuid entity_type_id PK
        string code UK
        string display_name
        boolean is_active
    }
    TENANT_REGISTRATION {
        uuid tenant_id PK,FK
        uuid registration_id PK
        uuid registration_type_id FK
        string registration_number
        string registering_authority
        string jurisdiction_code
        date registered_on
        uuid status_id FK
    }
    REGISTRATION_TYPE_MASTER {
        uuid registration_type_id PK
        string code UK
        string display_name
        boolean is_active
    }
    REGISTRATION_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    TENANT_STATUS {
        uuid status_id PK
        string code UK
        string display_name
        boolean is_active
    }
    USER_IDENTITY {
        uuid user_id PK
        string identity_provider_subject UK
        uuid status_id FK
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
    ACCOUNTING_PERIOD {
        uuid tenant_id PK,FK
        uuid period_id PK
        date start_date
        date end_date
        uuid status_id FK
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
        string account_type
        string normal_balance
        boolean is_postable
    }
    JOURNAL_ENTRY {
        uuid tenant_id PK,FK
        uuid entry_id PK
        uuid period_id FK
        uuid reversal_of_entry_id FK
        uuid created_by FK
        uuid posted_by FK
        uuid opening_balance_setup_id FK
        uuid import_batch_id FK
        bigint entry_number
        string entry_kind
        uuid source_kind_id FK
        date transaction_date
        string description
        uuid status_id FK
        bigint posting_sequence
    }
    JOURNAL_SOURCE_KIND {
        uuid source_kind_id PK
        string code UK
        string display_name
        boolean is_active
    }
    OPENING_BALANCE_SETUP {
        uuid tenant_id PK,FK
        uuid setup_id PK
        int version_no
        date as_of_date
        uuid status_id FK
        uuid completed_by FK
        timestamptz completed_at
    }
    OPENING_BALANCE_SETUP_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    JOURNAL_ENTRY_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    JOURNAL_LINE {
        uuid tenant_id PK,FK
        uuid entry_id PK,FK
        smallint line_number PK
        uuid account_id FK
        numeric debit_amount
        numeric credit_amount
        string object_head_code
    }
    JOURNAL_LINE_CLASSIFICATION {
        uuid tenant_id PK,FK
        uuid entry_id PK,FK
        smallint line_number PK,FK
        string dimension_code PK
        string dimension_value
    }
    EVIDENCE_DOCUMENT {
        uuid tenant_id PK,FK
        uuid document_id PK
        string opaque_object_key
        string checksum
        string media_type
        uuid uploaded_by
        uuid scan_status_id FK
    }
    DOCUMENT_SCAN_STATUS {
        uuid scan_status_id PK
        string code UK
        string display_name
    }
    JOURNAL_ENTRY_DOCUMENT {
        uuid tenant_id PK,FK
        uuid entry_id PK,FK
        uuid document_id PK,FK
        string evidence_role
    }
    BANK_ACCOUNT {
        uuid tenant_id PK,FK
        uuid bank_account_id PK
        uuid ledger_account_id FK
        string masked_identifier
    }
    REPORT_MAPPING_VERSION {
        uuid tenant_id PK,FK
        uuid mapping_version_id PK
        string jurisdiction
        string entity_class
        string effective_period
        uuid status_id FK
    }
    REPORT_MAPPING_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    ACCOUNT_REPORT_MAPPING {
        uuid tenant_id PK,FK
        uuid mapping_version_id PK,FK
        uuid account_id PK,FK
        string report_code PK
        string report_row_code
    }
    REPORT_TEMPLATE {
        uuid template_id PK
        uuid tenant_id FK
        string jurisdiction
        string report_code
    }
    REPORT_TEMPLATE_VERSION {
        uuid template_id PK,FK
        int version_no PK
        uuid status_id FK
        date effective_from
        date effective_to
    }
    TEMPLATE_VERSION_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    REPORT_RUN {
        uuid tenant_id PK,FK
        uuid report_run_id PK
        uuid period_id FK
        uuid template_id FK
        int template_version_no FK
        uuid mapping_version_id FK
        bigint ledger_cutoff_sequence
        uuid status_id FK
        uuid requested_by FK
    }
    REPORT_RUN_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    REPORT_RUN_SIGNATORY {
        uuid tenant_id PK,FK
        uuid report_run_id PK,FK
        smallint ordinal PK
        string signer_role
        string name_snapshot
        string credential_snapshot
        uuid trustee_appointment_id FK
    }
    TRUSTEE_APPOINTMENT {
        uuid tenant_id PK,FK
        uuid appointment_id PK
        uuid trustee_id FK
        date starts_on
        date ends_on
    }
    AUDIT_EVENT {
        uuid tenant_id PK,FK
        uuid event_id PK
        uuid actor_user_id FK
        string action
        string object_type
        uuid object_id
        timestamptz occurred_at
        string correlation_id
    }
    OUTBOX_MESSAGE {
        uuid tenant_id PK,FK
        uuid message_id PK
        string message_type
        string payload_reference
        timestamptz created_at
        timestamptz dispatched_at
    }
    ANNUAL_BUDGET {
        uuid tenant_id PK,FK
        uuid budget_id PK
        uuid period_id FK
        int version_no
        uuid status_id FK
        string rule_version
    }
    ANNUAL_BUDGET_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
    HISTORICAL_IMPORT_BATCH {
        uuid tenant_id PK,FK
        uuid import_batch_id PK
        uuid period_id FK
        uuid source_document_id FK
        uuid uploaded_by FK
        uuid confirmed_by FK
        string import_kind
        string source_template_version
        numeric source_debit_total
        numeric source_credit_total
        uuid status_id FK
    }
    BUDGET_LINE {
        uuid tenant_id PK,FK
        uuid budget_id PK,FK
        int line_no PK
        string side
        uuid account_id FK
        numeric amount
    }
    TAX_FILING_METADATA {
        uuid tenant_id PK,FK
        uuid tax_metadata_id PK
        uuid period_id FK
        string itr_acknowledgment_no
        date filing_date
        uuid registration_status_id FK
    }
    TAX_REGISTRATION_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
~~~

## Governance and statutory registers

~~~mermaid
erDiagram
    TENANT ||--o{ COMMITTEE_PERSON : records
    COMMITTEE_PERSON ||--o{ COMMITTEE_APPOINTMENT : serves_as
    DESIGNATION_MASTER ||--o{ COMMITTEE_APPOINTMENT : classifies
    DESIGNATION_MASTER ||--o{ DESIGNATION_RULE_VERSION : governed_by
    TENANT ||--o{ TRUSTEE : records
    TRUSTEE ||--o{ TRUSTEE_APPOINTMENT : serves_as
    TENANT ||--o{ FIXED_DEPOSIT : tracks
    ACCOUNT o|--o{ FIXED_DEPOSIT : represented_by
    TENANT ||--o{ INVESTMENT_RECORD : tracks
    ACCOUNT o|--o{ INVESTMENT_RECORD : represented_by
    TENANT ||--o{ PROPERTY_RECORD : owns
    PROPERTY_RECORD ||--o{ PROPERTY_EVENT : changes
    TENANT ||--o{ ASSISTANCE_DRAFT : proposes
    JOURNAL_ENTRY o|--o{ ASSISTANCE_DRAFT : may_create
    EVIDENCE_DOCUMENT o|--o{ ASSISTANCE_DRAFT : informs
    ASSISTANCE_DISPOSITION_STATUS ||--o{ ASSISTANCE_DRAFT : governs

    COMMITTEE_PERSON {
        uuid tenant_id PK,FK
        uuid person_id PK
        string name
        string contact_reference
    }
    COMMITTEE_APPOINTMENT {
        uuid tenant_id PK,FK
        uuid appointment_id PK
        uuid person_id FK
        string designation_code FK
        date starts_on
        date ends_on
    }
    DESIGNATION_MASTER {
        string designation_code PK
        string display_name
        string appointment_scope
        boolean is_active
    }
    DESIGNATION_RULE_VERSION {
        string designation_code PK,FK
        string jurisdiction PK
        string entity_class PK
        int version_no PK
        date effective_from
        date effective_to
        int max_concurrent_holders
        int max_posts_per_person
        string reviewer_reference
    }
    TRUSTEE {
        uuid tenant_id PK,FK
        uuid trustee_id PK
        string name
        string restricted_tax_identifier
    }
    TRUSTEE_APPOINTMENT {
        uuid tenant_id PK,FK
        uuid appointment_id PK
        uuid trustee_id FK
        date starts_on
        date ends_on
    }
    FIXED_DEPOSIT {
        uuid tenant_id PK,FK
        uuid fixed_deposit_id PK
        uuid account_id FK
        string institution
        date opened_on
        date maturity_on
        boolean is_sec35_approved
    }
    INVESTMENT_RECORD {
        uuid tenant_id PK,FK
        uuid investment_id PK
        uuid account_id FK
        string instrument_type
        boolean is_sec35_approved
    }
    PROPERTY_RECORD {
        uuid tenant_id PK,FK
        uuid property_id PK
        string description
        string property_reference
    }
    PROPERTY_EVENT {
        uuid tenant_id PK,FK
        uuid property_event_id PK
        uuid property_id FK
        string event_type
        string sec36_order_no
        date occurred_on
    }
    ASSISTANCE_DRAFT {
        uuid tenant_id PK,FK
        uuid assistance_id PK
        uuid entry_id FK
        uuid document_id FK
        string model_version
        uuid disposition_status_id FK
    }
    ASSISTANCE_DISPOSITION_STATUS {
        uuid status_id PK
        string code UK
        string display_name
    }
~~~

## How to read and use this diagram

### Entity groups

- **Tenant and identity:** A tenant is one trust/society customer. A user identity is a login account. Tenant membership joins them, so one login can belong to multiple tenants. The membership carries that tenant's Read-only or Write access plus a Tenant Admin profile-management permission. Product-company platform roles are held separately and do not imply tenant access. Tenant Admins can view all tenant documents; other users can view only documents they uploaded.
- **Entity type and legal registrations:** Entity type is a controlled product category chosen from ENTITY_TYPE_MASTER (Trust or Society for V1). TENANT_REGISTRATION stores tenant-supplied registration information; one tenant can have multiple. V1 does not verify legal eligibility or treat profile data as proof of statutory reporting eligibility.
- **Status master data:** Lifecycle status columns are UUID foreign keys to domain-specific status tables. Each table holds stable codes and display labels (plus domain-specific flags), not arbitrary user-entered text. For example, the tenant status catalog can define which tenant states allow service, while the membership catalog defines whether the membership grants access. A foreign key prevents unknown status IDs; the application and, where warranted, database routines must also enforce allowed state transitions.
- **Accounting core:** An accounting period contains journal entries. Each entry has one or more journal lines; every line references an account from that tenant's chart. Posted lines are the source for accounting reports. A reversal points back to the entry it corrects.
- **Direct UI capture:** A Write user enters date, transaction type, amount, and free-text description, then allocates the amount to one or more tenant accounts. The system builds balanced journal lines and rejects a transaction if debits do not equal credits. There is no separate Maker/Checker stage; `created_by` and `posted_by` preserve the acting user.
- **Evidence and AI:** Evidence documents are tenant-owned metadata for private object-storage files. Link them to entries through the join table. An assistance draft stores an AI/manual proposal and may reference a document or draft entry; it is not itself a posted accounting record.
- **Report generation:** Versioned account mappings connect the chart to statutory rows. Versioned templates control presentation. A report run records which period, mapping, template, and ledger cutoff were used, plus the signatories printed on that run.
- **Historical comparison imports:** A confirmed import batch stores prior-year transaction rows, source provenance, and control totals. Imported transactions become journal entries linked to the batch and support previous-year comparisons. Opening balances are posted separately through the onboarding flow.
- **Governance and statutory registers:** Committee members and trustees are separate people/appointment records. Committee appointments reference a controlled designation master and rule version. Budgets, investments, fixed deposits, and property events provide extra inputs to financial and exception reports.

### Relationship notation

The connector at each end describes how many rows can participate: `||` means exactly one, `o|` means zero or one, `o{` means zero or many, and `|{` means one or many. Read a relationship from either end. For example, one journal entry has one or more journal lines; every journal line belongs to exactly one journal entry.

In entity boxes, PK marks a primary key, FK a foreign key, and UK a unique value. For tenant-owned rows, keys commonly include both tenant_id and the row ID. The Mermaid diagram abbreviates some composite keys and does not show every FK column; refer to the detailed table proposal before implementing constraints.

### Example transaction path

1. A Write user can either enter transaction details directly in the UI or upload supporting evidence for assistance. In either path, the API checks membership; an uploaded receipt is stored as a private tenant document.
2. For assisted entry, AI extracts transaction facts and proposes a category. The API resolves that category against only this tenant's chart and leaves it unresolved if no account matches.
3. The Write user reviews and confirms the entry; the posting service writes balanced journal lines for the same tenant, checks the period, precision, and accounts, and records an audit event. Its source_kind_id references the controlled source-kind master, distinguishing manual from chat-assisted, document-assisted, or imported entries.
4. A report run aggregates posted lines using the selected report mapping and template versions. Later transactions or reversals don't silently change the saved report run's cutoff.

## Design notes

- Tenant membership carries Read-only or Write access. Product-company platform roles are independent and grant no implicit access to tenant accounting data.
- Use line-level object-purpose classification for the five Schedule IX heads where applicable; account mapping alone may not identify the purpose of an expense.
- Published template versions are immutable. Keep report layout, account mapping, and statutory calculation/rule versions separate.
- Store an immutable posting sequence or equivalent cutoff on each report run so later backdated entries/reversals do not alter the source population of a prior run.
- Report signatories retain a name/credential snapshot as printed, optionally linked to an effective trustee appointment. Committee roles and trustees are distinct.
- Designations are shared reference/master data, while applicable rule versions are selected by jurisdiction, entity class, and effective date. Appointment rows store the designation key, not a label. Rules that span multiple designations (for example, a person may hold only one active post overall) need an explicit committee-level rule and validation, not an enum value.
- Status fields across the diagram are UUID foreign keys to status masters. The short code and display label live in the corresponding master table. This prevents typos and inconsistent spellings; a database enum/check constraint could be considered for immutable technical states, but this draft consistently models states as reference data.
- Private object storage is not protected by PostgreSQL RLS. The API authorizes every file access and issues short-lived download links.
- The ERD omits detailed bank reconciliation, filing, Section 22 change-report, and general-purpose document-link workflows until the pilot accountant confirms requirements.

