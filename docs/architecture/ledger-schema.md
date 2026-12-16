# Ledger database schema proposal

**Status:** Draft. This is a conceptual PostgreSQL design for review with the product owner and accountant before migrations are written.

See the broader [entity relationship diagram](entity-relationship.md) and [design review](design-review.md) for SaaS tenancy, reporting, and architecture assessment.

## Core choice

Use one canonical `journal_entries` record for a captured transaction and its ledger posting. Its `journal_lines` represent the accounting effect. A journal entry can be a draft while the user reviews it; only posted entries feed books and financial reports. This avoids keeping a separate “transaction amount” record that can drift from the ledger. The journal header references the controlled `transaction_type_master` (`INCOME`, `EXPENSE`, `TRANSFER`); transaction amount totals are derived from its lines, not copied into a second authoritative amount field.

Chat/document extraction fills a draft journal entry. A Write user reviews and confirms it; V1 has no separate Checker approval. The model never creates or posts journal lines.

## Entity map

```mermaid
erDiagram
    TENANTS ||--o{ ACCOUNTING_PERIODS : owns
    TENANTS ||--o{ ACCOUNTS : owns
    TENANTS ||--o{ JOURNAL_ENTRIES : owns
    ACCOUNTING_PERIODS ||--o{ JOURNAL_ENTRIES : contains
    JOURNAL_ENTRIES ||--|{ JOURNAL_LINES : contains
    ACCOUNTS ||--o{ JOURNAL_LINES : receives
    JOURNAL_ENTRIES ||--o{ JOURNAL_ENTRY_DOCUMENTS : attaches
    EVIDENCE_DOCUMENTS ||--o{ JOURNAL_ENTRY_DOCUMENTS : supports
    ACCOUNTS ||--o| BANK_ACCOUNTS : maps_to
```

All tenant-owned tables carry `tenant_id`. User identities/memberships live in the separate Tenant Management database. Cross-database tenant and actor identifiers (for example `created_by`, `posted_by`, `uploaded_by`) are UUID values enforced by service authorization and provisioning/reconciliation workflows, never cross-database foreign keys. Accounting-local references use tenant-aware foreign keys. The API and PostgreSQL RLS both enforce tenant scope.

### Tenant profile, contacts, addresses, and accounting settings

Keep the authoritative profile in Accounting, separate from the minimal tenant directory in Tenant Management. Use `tenant_addresses` and `tenant_contacts` as tenant-scoped, effective-dated child collections; `address_kind`/`contact_kind` identify registered/correspondence or primary/accounting contact. `tenant_accounting_settings` is one-to-one with the Accounting tenant root and contains:

- Financial-year start/end, initially defaulted to 1 April–31 March. Setup may configure the dates and locks them against ordinary edits after the first booked transaction.
- `amount_decimal_places`, constrained to 2 or 4, default 2; monetary storage remains `numeric(18,4)`.
- INR currency and cash-basis accounting in V1.
- `commenced_in_current_fy` plus the applicable FY start date; this controls prior-year comparative display and does not waive opening balances.

### Controlled transaction types and tenant defaults

Seed `transaction_type_master` with `INCOME`, `EXPENSE`, and `TRANSFER`; these are controlled reference rows, not arbitrary strings or PostgreSQL enum literals. `journal_entries.transaction_type_id` is a local FK to this master. `tenant_transaction_account_defaults` maps each tenant/type/line-role to its suggested account. At entry time, the user can override the suggested accounts. The API validates all selected accounts against the same tenant chart and builds balanced lines. A transaction header is useful for filtering/listing income, expense, and transfers; accounting balances still come exclusively from posted journal lines.

## Proposed tables

### Tenant accounting settings

Phase 2A implements a one-to-one `tenant_accounting_settings` row with tenant RLS, a version counter, a recurring FY start month/day, and an irreversible application lock. Posting must set the lock within the first booking transaction. The current implementation does not yet include journal posting.

The settings are:

- `amount_decimal_places` — small integer constrained to 2 or 4; default 2. Monetary columns use `numeric(18,4)` storage, and validation/rendering follow this setting.
- `commenced_in_current_fy` — explicit onboarding choice for the active financial year. If true, comparative Previous Year values are Not Applicable. Retain the relevant financial-year identifier/date so the choice is not an unqualified permanent flag.
- Financial-year start/end dates are configured during initial tenant setup, defaulting to 1 April–31 March. Lock ordinary changes after the first booked transaction; require a controlled migration for corrections.

### Controlled status catalogs

Lifecycle status columns are UUID foreign keys to domain-specific reference tables such as accounting_period_statuses and journal_entry_statuses. Each catalog row has a stable unique code and display label; business rows do not store free-form status text. A foreign key prevents unknown status values, while application/state-transition rules prevent invalid transitions (for example, a posted entry cannot return to draft). These status catalogs are seeded and versioned as product reference data, not editable labels on individual tenant records.

### `accounting_periods`

One row per society accounting period/year.

- `tenant_id`, `period_id` — composite primary key.
- `start_date`, `end_date` — end must be on or after start; periods for one tenant must not overlap.
- `status_id` — UUID foreign key to `accounting_period_statuses`; candidate states include open, closed, and locked. Confirm the final workflow.
- `closed_at`, `closed_by`, timestamps.
- Unique constraint on `(tenant_id, start_date)`; validate no overlap in the service or with an exclusion constraint.

### `accounts`

Society's chart of accounts and report classification.

- `tenant_id`, `account_id` — composite primary key.
- `code`, `name` — unique account code per tenant.
- `account_type` — validated values such as asset, liability, fund/equity, income, expense.
- `normal_balance` — debit/credit expectation for display and validation.
- `parent_account_id` — optional hierarchy, with tenant-aware self-reference.
- `active_from`, `active_to`, `is_postable`.
- Optional control metadata: cash/bank/FD type, report grouping, and configuration status.

Store formal schedule/report mappings separately and version them; do not hard-code statutory line meanings into account names.

### `journal_entries`

One captured financial event or journal adjustment.

- `tenant_id`, `entry_id` — composite primary key.
- `entry_number` — human-readable number, unique within tenant (numbering policy to be decided).
- `transaction_type_id` — required FK to the controlled transaction-type master (income, expense, or transfer for V1). Origin (`source_kind_id`) and workflow status are separate concepts; neither should be overloaded as transaction type.
- `transaction_date` — effective accounting date; `document_date` may differ.
- `period_id` — period containing the effective date.
- `status_id` — UUID foreign key to `journal_entry_statuses`; states include draft, posted, and void (void only before posting). Posted corrections use a new reversing/correcting entry, not a mutation.
- `description`, optional `counterparty_name` (free text initially), `payment_method`, and `external_reference` (which may hold an externally issued receipt/reference number). V1 has no application-issued receipt number. A structured party/member reference can be added later if the workflows require it.
- `source_kind_id` — UUID foreign key to the controlled `journal_source_kinds` master table. Seeded codes may include manual, chat-assisted, document-assisted, import, opening balance, and adjustment; do not store free-form source labels on journal entries.
- `entered_by`, `posted_by`, `created_at`, `confirmed_at`, `posted_at`. Write users and Tenant Admins can post; V1 has no second-person Checker approval.
- `import_batch_id` — nullable FK to `historical_import_batches` for transaction rows loaded from prior-year transaction imports.
- `reversal_of_entry_id` — nullable link to the posted entry being reversed.
- `idempotency_key` — optional unique key per tenant to prevent duplicate submission from retries.

A receipt/payment header stores descriptive event information. The authoritative amount and account effect are the journal lines. A displayed total can be calculated from lines, or stored as a checked cache only if performance later requires it.

### `journal_lines`

The immutable accounting effect for a journal entry.

- `tenant_id`, `entry_id`, `line_number` — composite primary key.
- `account_id` — composite foreign key `(tenant_id, account_id)` to `accounts`.
- Optional line description, counterparty/reference, and future dimensions (fund/project) only if validated as needed.
- `debit_amount`, `credit_amount` — `numeric(18,4)` storage, non-negative, and exactly one side greater than zero for a normal line. Enforce the tenant's configured precision (2 or 4 decimal places; default 2) at validation/posting time.
- Every line must have the same tenant as its journal header and account.

A database check can validate each line, but a normal row `CHECK` cannot sum sibling lines to ensure the whole entry balances. The posting command must check that `SUM(debit_amount) = SUM(credit_amount)` inside the same database transaction before changing status to posted. A deferred constraint trigger can be considered if the project wants the database to enforce the cross-row sum independently as well. On posting, also verify the entry date falls inside the selected period.

For onboarding, store an opening-balance setup state and as-of date at the start of the current financial year. Record applicable balances as a balanced opening journal entry; unused accounts do not require explicit zero rows. Normal transaction posting must check for a completed opening-balance setup and fail closed if it is missing or incomplete.

### `evidence_documents` and `journal_entry_documents`

Keep file bytes in private object storage; PostgreSQL stores the protected metadata and relationship.

`evidence_documents` fields: `tenant_id`, `document_id`, opaque `object_key`, original filename, media type, byte size, checksum, uploader, upload time, scan/extraction state, and retention/deletion metadata.

`journal_entry_documents` links a document to one or more draft/posted entries and records the relationship (invoice, receipt, bank advice, FD certificate, other). Both sides use tenant-aware foreign keys. Read/download authorization checks tenant membership and uploader-or-Tenant-Admin permission before issuing a short-lived URL. Never expose a raw container/object path as authorization.

### `bank_accounts`

Represents external bank account metadata and maps it to exactly one ledger account.

- `tenant_id`, `bank_account_id`.
- `ledger_account_id` with tenant-aware foreign key and uniqueness.
- Masked account identifier, bank/branch metadata, currency, active dates.
- Avoid storing online banking credentials in this table.

Bank statements and BRS workpaper items can be separate later tables linked to this bank account and year-end report run. The ledger remains the source for the book balance; the statement is uploaded evidence.

### `entry_assistance` (optional)

Stores the provenance of chat/document-assisted drafts without making the model output authoritative.

- `tenant_id`, `assistance_id`, `entry_id` — tenant-scoped IDs linking an attempt to its draft entry.
- `input_kind`, `model_name/version`, `extraction_rules_version`, `created_at`.
- Structured extracted fields, uncertainty flags, and user corrections; persist only the interaction data needed for review/audit.
- Store document text only if a retention need is approved. If stored, apply the same tenant RLS, access, retention, and deletion controls as the source document.
- No cross-tenant retrieval or shared training from tenant-specific records.

### Upload batches and historical transaction imports

Prior-year and optional current-FY transaction imports are processed asynchronously through RabbitMQ and a background worker. The API stores the uploaded file privately and creates the import batch plus outbox message in one database transaction. A worker receives only tenant ID, batch ID, and correlation/job metadata; it establishes authorized tenant context and loads file/batch data from the database/storage. The UI reads durable batch state for progress and results. Normal manual entry starts in the current FY after opening balances are set.

- Use a tenant-scoped `upload_batches` row for each spreadsheet file/queue job, with source period/import kind, private source object, template version, uploader and confirming Write-user UUIDs, control totals, progress counts, and controlled status. Actor UUIDs refer to Tenant Management and have no FK; service authorization verifies the actor.
- Store each source row in `import_batch_rows`, including source row number/reference, normalized payload, controlled validation status, error code/detail, and the created journal-entry reference for accepted rows. This makes valid/invalid row state durable and exportable after processing.
- Validate every imported transaction date, account allocation, tenant account reference, precision, and debit/credit balance. Show invalid rows in the UI and allow export for correction and re-upload; valid rows can be accepted independently. Check control totals (income, expenses, opening/closing cash and bank where supplied, and balanced debits/credits).
- Imported transactions become journal entries marked with import source and batch provenance; do not present them as manually entered contemporaneous records.
- Opening balances remain a separate onboarding flow and become balanced opening-balance journal entry/entries at the recorded cutover date.
- Preserve the imported source and processing history. Queue redelivery/retries must be safe within one batch so already accepted row indices are not posted twice. V1 does not detect duplicates across separate import batches; a user re-uploading accepted rows may create duplicate activity.
- An individual receipt or paid-bill file is an evidence document linked to a transaction, not an import batch. Evidence is private and visible only to its uploader and Tenant Admin, with the agreed 2 MB/type and one-year-after-FY retention limits.
- Account suggestions are resolved by the API against the active tenant's chart; persist only validated tenant-owned references. Reject foreign-tenant references at draft update and posting. An unmatched suggestion remains unresolved; assistance cannot create chart accounts or post entries.
### `account_report_mappings`

Versioned mapping from account (and, if approved, transaction attributes) to report lines.

- `tenant_id`, `mapping_version_id`, `account_id`, `report_code`, effective dates, reviewer/source metadata.
- Unique mapping per account/report version as required by the reviewed format.
- Preserve old versions so a prior year report can be reproduced.

### Operational diagnostics and future durable audit events

V1 requires structured operational logs, metrics, and traces with tenant/correlation context, redaction, restricted access, and defined retention. These are not an Accounting database `audit_events` table. A durable append-only business audit event subsystem (entry changes, posting, reversals, document access, reports, and period actions) is deferred; if added later, actor IDs remain opaque Tenant Management UUIDs and no document contents/secrets belong in event details.

## Illustrative SQL shape

This is a sketch only; migrations need chosen UUID/identity, account code, precision, and constraint conventions.

```sql
CREATE TABLE journal_entries (
  tenant_id uuid NOT NULL,
  entry_id uuid NOT NULL,
  entry_number bigint NOT NULL,
  transaction_type_id uuid NOT NULL REFERENCES transaction_type_master (transaction_type_id),
  transaction_date date NOT NULL,
  document_date date,
  period_id uuid NOT NULL,
  status_id uuid NOT NULL REFERENCES journal_entry_statuses (status_id),
  description text NOT NULL,
  source_kind_id uuid NOT NULL REFERENCES journal_source_kinds (source_kind_id),
  entered_by uuid NOT NULL,
  posted_by uuid,
  created_at timestamptz NOT NULL DEFAULT now(),
  posted_at timestamptz,
  reversal_of_entry_id uuid,
  PRIMARY KEY (tenant_id, entry_id),
  UNIQUE (tenant_id, entry_number),
  FOREIGN KEY (tenant_id, period_id)
    REFERENCES accounting_periods (tenant_id, period_id),
  FOREIGN KEY (tenant_id, reversal_of_entry_id)
    REFERENCES journal_entries (tenant_id, entry_id)
);

CREATE TABLE journal_lines (
  tenant_id uuid NOT NULL,
  entry_id uuid NOT NULL,
  line_number smallint NOT NULL,
  account_id uuid NOT NULL,
  line_description text,
  debit_amount numeric(18,4) NOT NULL DEFAULT 0 CHECK (debit_amount >= 0),
  credit_amount numeric(18,4) NOT NULL DEFAULT 0 CHECK (credit_amount >= 0),
  PRIMARY KEY (tenant_id, entry_id, line_number),
  FOREIGN KEY (tenant_id, entry_id)
    REFERENCES journal_entries (tenant_id, entry_id),
  FOREIGN KEY (tenant_id, account_id)
    REFERENCES accounts (tenant_id, account_id),
  CHECK ((debit_amount > 0 AND credit_amount = 0)
      OR (credit_amount > 0 AND debit_amount = 0))
);
```

Production tables should add appropriate RLS policies and grants. Enable RLS on each tenant-owned table; set the tenant context transaction-locally after the API authorizes the user. Use a restricted runtime DB role and separate migration credentials. RLS is tenant-level defense in depth; the API still applies Read-only/Write permissions. See [architecture overview](overview.md) for the PostgreSQL RLS design and caveats.

## Posting transaction (atomic)

Within one PostgreSQL transaction, the posting service should:

1. Load the submitted draft under the authorized tenant and lock it against concurrent posting.
2. Check authorized Write-user confirmation and posting permission, period open state, dates, active/postable accounts, required source fields, and evidence links.
3. Check every journal line is valid and the sum of debits equals the sum of credits at the configured precision.
4. Set `posted_by` and posting metadata and transition the entry to `posted`. Emit structured operational telemetry with correlation ID; durable business audit events are deferred from V1.
5. Commit all changes together. On any failure, roll back the entire posting.

Report queries filter strictly to `status = 'posted'` and the selected tenant/period. Drafts and void drafts never affect the trial balance, general ledger, cash book, or statements. Add database enforcement (for example, triggers or tightly scoped posting functions plus grants) so a posted entry and its lines cannot be edited or deleted through ordinary application operations. Corrections are new linked reversal entries. Test cross-tenant access and attempts to mutate posted rows at the database boundary.

## Example posted records

For a posted ₹3,000 electricity payment from the society's bank account:

`journal_entries`: kind=`payment`, date and period, description=`Electricity bill`, source-kind reference to the `manual` master row, status=posted.

`journal_lines`:

| Line | Account | Debit | Credit |
|---|---|---:|---:|
| 1 | Approved electricity expense account | 3,000.00 | 0.00 |
| 2 | Society bank ledger account | 0.00 | 3,000.00 |

A ₹10,000 transfer from Bank A to Bank B has Bank B debited and Bank A credited. It creates no income or expense line, so it does not inflate the Income & Expenditure report.

## Report queries over this schema

- Trial balance: sum posted debits/credits by account for the period (and opening balance where applicable).
- General ledger: posted lines by account/date, ordered deterministically, with entry number, description, and running balance.
- Cash book: lines for accounts configured as cash, ordered by date and entry number.
- Bank books: same query per mapped bank ledger account.
- Balance sheet and income/expenditure drafts: aggregate by versioned `account_report_mappings`.
- BRS: compare bank-account ledger closing balance with uploaded statement closing balance and explicit reconciling items.
- Source-document bundle: join report entries to evidence metadata, then authorize and fetch tenant-private objects.

## Main design questions

- V1 cash basis is selected. Financial-year dates remain to be confirmed. Tenant precision is 2 decimals by default with a 4-decimal option; store up to 4 decimals and validate against the tenant setting.
- Decide if drafts are visible to all authorized tenant users or only their creator.
- Write users can post during booking or from the transaction dashboard; Tenant Admins can post, reverse, and close/reopen periods/FYs. Enforce these rules in API authorization and database posting/period-control operations, with every action audited.
- Decide which account balances are required at onboarding and how to handle receivables/payables, restricted funds, grants, taxes, accruals, and fixed-deposit interest in later phases.
- Confirm account/report mapping ownership, versioning, and accountant sign-off.
- Confirm retention rules for original evidence and AI-derived artifacts.



## Diagnostic logging is separate

V1 operational logs go to a dedicated logging/monitoring platform, not into ledger tables. Correlate events with request/trace IDs and job IDs, while keeping raw descriptions, evidence contents, prompts, and extracted text out of diagnostic logs. A durable business audit trail is deferred and should be designed separately if brought into scope.
