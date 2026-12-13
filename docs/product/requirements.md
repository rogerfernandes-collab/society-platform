# Product requirements

**Status:** Draft, based on initial product notes

Use stable IDs and testable statements. The rows below record intent from discovery; acceptance criteria remain to be refined.

## V1 jurisdiction boundary

- **REQ-053 — Maharashtra V1:** V1 targets Trust and Society tenant profiles in Maharashtra. V1 does not verify public-trust, Charity Commissioner, cooperative-registry, or statutory-reporting eligibility and does not block onboarding on that basis. Registration details may be entered as tenant profile data. Do not claim that an entity is legally eligible or generate statutory forms as part of V1.


## Tenant setup and profile

- **REQ-001 — Product-company provisioning:** An authorized product-company administrator can create a trust/society tenant and provision initial tenant access; public self-registration is disabled.
- **REQ-002 — Tenant profile:** Tenant Admins can maintain tenant name, address, contact details, entity type, and registration details in Phase 1A; committee members, trustees, and report signatories are Phase 1B. Seed registration types as Maharashtra Society, Maharashtra Public Trust, and Maharashtra Private Trust. Registration type, number, registering authority, and registration date are required; evidence is optional. Profile records are user-entered data and are not eligibility-verified in V1.
- **REQ-069 — Separate profile collections and accounting settings:** Accounting stores one authoritative tenant profile plus tenant-scoped address and contact records, allowing more than one address/contact and preserving effective dates. A one-to-one tenant accounting settings record stores configurable financial-year start/end dates and lock, INR currency, V1 cash basis, 2-or-4 decimal precision (default 2), and the commenced-current-FY comparative flag and its applicable FY. Financial-year defaults to 1 April–31 March and becomes immutable through ordinary settings edits after the first booked transaction.
- **REQ-003 — Committee history:** Authorized users can record committee member name, contact details, a designation selected from the active designation master, and effective start/end dates. Free-text designations are not accepted.
- **REQ-004 — Financial year setup:** Default each tenant to 1 April–31 March. Tenant Admin can configure the financial year during initial setup. Lock the financial-year configuration after the first transaction is booked; changing it after that requires a controlled migration, not an ordinary setting edit. Retain profile/committee history by effective date.
- **REQ-005 — Committee constraints:** Validate appointments against effective-dated designation and committee rules from master data, including applicable holder limits and incompatible/duplicate posts. The proposed limits are at most one Secretary, President, and Treasurer at a time, and at most one post per person; confirm applicability and overlap semantics with the product owner before configuration.
- **REQ-006 — Election cycle:** Committee elections are expected every three years. Define whether the system only records dates or also tracks reminders/compliance.

## Accounting and documents

See [transaction capture and report design](../domain/transaction-capture.md) for the proposed form fields, posting lifecycle, and ledger effects. The [statutory reports and export specification](reports-exports.md) defines report content, comparative columns, sign-off fields, and regulatory questions.

- **REQ-010 — Manual transactions:** Write users can enter V1 income, expense, and transfer transactions directly in the tenant web UI. Initial income categories are membership fees, donations, bank interest, and rental income. Initial expense categories are rent payments, utilities, repairs and maintenance, meeting expenses, food and beverages, maintenance materials, miscellaneous expenditure, and reimbursements.
- **REQ-065 — Reimbursement posting details:** Post reimbursements to the configured separate reimbursement expense account unless an authorized booking override is made. Claimant, claim reference, purpose, and supporting evidence fields are optional in V1.
- **REQ-011 — Balanced books:** Posted accounting transactions use balanced debit/credit journal lines and preserve the effective transaction date, financial period, accounts, amounts, narration, creator, and optional evidence links. Backdated entries are allowed within an open financial year. Financial-year closing occurs at the year boundary.
- **REQ-012 — Chat draft:** A user can describe a transaction in chat; the system returns a proposed classification, accounts, amount, date, payee/payer, and uncertainty or missing fields.
- **REQ-013 — Assisted-entry review:** AI may prepare only a draft. A Write user reviews and confirms the complete proposal; no second-person Maker/Checker approval is required in V1.
- **REQ-014 — Document-assisted draft:** A user can attach a PDF, Word, Excel, PNG, or JPG/JPEG file up to 2 MB. The V1 AI assistant focuses on reading income receipts and paid-bill evidence (PDF/images); extracted fields are shown for Write-user confirmation and linked to a proposed entry.
- **REQ-015 — Address check:** For premises expenses, the system may flag address differences against the society profile. Define matching rules and exception handling; this must not silently reject valid evidence.
- **REQ-016 — Receipt issuance (deferred):** V1 does not generate or issue receipts. Users may attach externally issued receipts as supporting evidence. Future numbering is proposed as YYYYMMDD plus a sequential number; confirm sequence width before adding receipt issuance.
- **REQ-017 — Posting and corrections:** Read-only and Write remain the two accounting access levels; there is no Maker/Checker approval. Write users can save transactions and post them during booking or later from the transaction dashboard. Tenant Admins can post, reverse posted transactions, and close/reopen periods. Posted entries are never silently overwritten; reversals create linked entries with actor, timestamp, and reason.
- **REQ-018 — Opening-balance gate:** Opening balances are entered or imported as at the start of the current financial year. Only applicable opening balances need entry; unused accounts do not require explicit zero rows. The opening entry must balance before ordinary transaction posting. A tenant commencing this FY still uses opening balances when it had activity before onboarding; the commencement flag controls previous-year comparison availability only. Mid-year transaction import is optional, and authorized backdated entries within the current FY are allowed.
- **REQ-064 — Financial-year lock:** The tenant's initial financial year defaults to 1 April–31 March and can be configured during initial setup. Once any transaction is booked, prevent ordinary changes to the FY dates; controlled migration is required for corrections.
- **REQ-019 — Cash-basis V1:** V1 records income when received and expenses when paid. Accrual and hybrid accounting workflows are deferred to a later phase; unpaid bills and unreceived income are not posted as V1 income/expense transactions.

## Reports

- **REQ-020 — Basic V1 reporting:** Generate two reports from posted journal lines and approved tenant account classifications: (1) Income & Expense / Income & Expenditure for a selected financial year and (2) a simplified Balance Sheet as at FY end. Keep bank interest and fixed-deposit interest separate in Income & Expense; show separate cash, bank, fixed-deposit, TDS, corpus, and life-membership rows/groups in the Balance Sheet. Include Current Year and Previous Year columns where data exists. These are internal reports, not statutory Schedule VIII/IX forms. Prepare sample layouts for pilot-accountant approval.
- **REQ-021 — Other books/workpaper bundle (deferred):** Trial balance, general ledger, cash/bank books, Receipt & Payment, and year-end evidence/reconciliation bundle are outside basic V1 reporting unless added by a later scope decision.
- **REQ-022 — Statutory schedules (deferred):** Schedule VII-A, exact statutory Schedule VIII/IX, IX-A/B/C/D and Rule 19 diagnostics are not V1 outputs. Add only after applicability, forms, mappings, and reviewer workflow are approved.
- **REQ-023 — Export and print:** Export reports to PDF and Excel; PDF output is laid out for A4 printing.
- **REQ-024 — Review status:** Reports can be marked prepared/reviewed, with reviewer and date, without representing that filing or independent audit has occurred.

## Platform constraints supplied by the user

- Frontend: Angular.
- API/services: modern .NET / ASP.NET Core 11, the latest release as of 27 November 2026, subject to Azure hosting and dependency compatibility. .NET 11 is Standard Term Support through 14 November 2028; review support and upgrade policy before production.
- Authentication: Use Keycloak as the OpenID Connect identity provider in local development and for the planned production deployment. Angular uses Authorization Code with PKCE; APIs validate access-token issuer, signature, lifetime, and audience. Product Admin does not require MFA in V1. Bootstrap the first Product Admin with a unique temporary password managed by Keycloak and require a password change at first login. Credentials are not stored in application databases. Production hosting, database, HA/recovery, TLS, and operations are deployment decisions.
- Database: managed PostgreSQL.
- Background report jobs: RabbitMQ.
- Local development file storage: Azurite; production: Azure storage service.
- AI extraction/classification: V1 uses a small model served locally by Ollama for receipt and paid-bill reading. The extraction pipeline may use OCR; keep receipt content and tenant context inside the application's controlled environment, and do not send it to an external LLM endpoint. Select the model and OCR implementation during technical design; all model output remains an unposted proposal and must pass tenant-scoped deterministic validation.

## Non-functional requirements

Define tenant isolation, recovery, availability, performance, accessibility, localization, retention, and support targets before implementation.


## Tenant access and stored documents

- **REQ-030 — Two tenant access levels:** Each tenant user has one of two access levels: Read-only or Write. Tenant Admin is a profile-management permission within these levels, not a third access level. Product-company administration is separate.
- **REQ-031 — Read-only access:** Read-only users can view records and reports for their own tenant but cannot create or change records.
- **REQ-032 — Write access:** Write users can create transactions and choose to post during booking or leave them unposted for posting from the transaction dashboard. There is no separate Maker/Checker approval. Tenant Admin is an additional permission, not a third accounting access level.
- **REQ-033 — Persistent evidence:** Persist uploaded documents as tenant records and link them to uploader and related transaction. Retain them for one year after the associated financial year, then delete them under the documented retention process.
- **REQ-034 — Tenant-private documents:** No user from another tenant or product-company administrator may read/retrieve accounting documents, including through guessed IDs, URLs, exports, or background jobs. Within a tenant, each uploaded document is visible to its uploader and Tenant Admins only.
- **REQ-035 — Tenant-isolated AI context:** Tenant-specific prompts, conversation state, extracted text, embeddings, retrieval results, and model inputs/outputs must not be available to another tenant. Each request must be authorized and scoped to the active tenant; shared generic product guidance must be kept separate from tenant-provided data.
- **REQ-054 — Tenant-scoped AI accounting proposals:** For an AI-assisted transaction in tenant A, the model may use only tenant A's authorized chart of accounts, mappings, periods, and records. Treat receipt contents and any account names/codes on them as untrusted evidence; do not retrieve, include, or return tenant B's data or account IDs. The server must reject any proposed account or record reference not belonging to tenant A and must not post or create ledger records for another tenant. If no valid tenant A account can be matched, return an unresolved proposal for human handling; the model cannot create chart accounts or post entries.
- **REQ-057 — Tenant Admin:** Tenant Admins can edit the tenant profile, committee/trustee/signatory data, invite/deactivate tenant users, post transactions, reverse posted transactions, and close/reopen financial years. This permission does not replace Read-only/Write accounting access levels.
- **REQ-058 — Period and posting states:** Transactions can be saved unposted or posted during booking. Write users and Tenant Admins can post unposted transactions from the transaction dashboard. Tenant Admins control reversals and period/year close/reopen. V1 keeps operational troubleshooting logs; durable accounting audit events are deferred and operational logs are not an audit trail.
- **REQ-059 — Product-company administration boundary:** Product-company administrators can provision tenants using tenant name, Trust/Society type, and initial admin email; administer tenant-user access; and disable/reactivate a tenant. Their directory shows only tenant name, type, and lifecycle status. They cannot access tenant accounting data or uploaded accounting documents. Disabling a tenant immediately blocks tenant API access and invalidates active application sessions.
- **REQ-060 — Tenant-level posting defaults:** Tenant Admins configure default ledger account mappings by transaction type. The transaction form uses these defaults and permits an authorized user to override them for an individual booking. Durable change history is deferred with the accounting audit trail; operational logs must not be presented as a transaction audit history.
- **REQ-070 — Controlled transaction types:** Seed a controlled transaction-type master with Income, Expense, and Transfer. Every captured transaction references one of these types. Tenant account defaults map a transaction type and line role to a suggested ledger account; users may override these suggestions. The journal header holds type/date/description and journal lines hold the authoritative split debit/credit accounting effect. Transaction type and source kind are distinct fields.
- **REQ-061 — Evidence file policy:** V1 accepts PDF, Word, Excel, PNG, and JPG/JPEG uploads up to 2 MB per file. Retain each upload for one year after its associated financial year. Within a tenant, only the uploader and Tenant Admins can access it.
- **REQ-062 — AI-assisted capture in V1:** Include AI-assisted reading of income receipts and paid-bill evidence in the first release. AI extracts/proposes transaction details and account allocation as an unposted draft; a Write user reviews and chooses whether to post. Tenant isolation and the AI cross-tenant guardrails in REQ-035/054 remain mandatory.
- **REQ-063 — Import batch repair:** Prior-year/current-FY import validation identifies row-level errors in the UI and provides an export of invalid rows for correction and re-upload. Valid rows may proceed independently. V1 does not implement duplicate/idempotency detection; this is a known limitation and may be revisited in V2 using AI-assisted checks.
- **REQ-066 — Queued import processing:** Import files are processed asynchronously through RabbitMQ and a background worker. The API creates a tenant-scoped batch and durable job/outbox record; the worker validates rows and control totals, records batch progress/errors, and makes accepted results available to the UI. Queue retries must not post a row twice within the same batch. V1 does not detect duplicate transactions across separate uploads.
- **REQ-071 — Durable upload-batch model:** Each spreadsheet import is represented by one tenant-scoped upload batch with source-file metadata, uploader/confirmation actor UUIDs, queue state, aggregate progress/control totals, and timestamps. Each source row has a durable row number, normalized payload, validation status/error detail, and optional created journal-entry reference. Batch and row status values come from controlled masters. An individual income receipt or paid-bill evidence file remains a document linked to a transaction, not an import batch. Cross-database actor UUIDs are validated by services and are never foreign keys into Tenant Management.
- **REQ-067 — UI routes and error states:** The Angular app redirects known legacy/alias paths to their canonical routes and handles unknown routes with an in-app 404 page; the web host must serve the SPA entry point for valid deep links and refreshes. Unauthenticated routes return to sign-in with a safe, validated return path; authenticated users without permission see an access-denied page. Missing tenant resources show not found without revealing cross-tenant existence. API/network failures and unexpected client errors show recoverable UI with retry/navigation options and a correlation reference where available. Never redirect to arbitrary user-supplied URLs.
- **REQ-068 — Live queue status:** Use ASP.NET Core SignalR for live import, document-processing, and report-job status notifications. RabbitMQ remains the work queue and the database remains the authoritative job/batch state. Notifications are tenant-authorized, contain only a resource ID and minimal progress/status metadata, and prompt the UI to fetch the latest state through the authorized API. The UI refreshes status after reconnect and falls back to polling while SignalR is disconnected.

Enforce document visibility (uploader or Tenant Admin only) and cross-tenant boundaries in both the API and database; PostgreSQL RLS is the current design proposal for a database-level guard.






## Observability and troubleshooting

- **REQ-036 — Diagnostic logging:** The system records structured, access-controlled operational logs for request failures, posting errors, report jobs, file processing, and AI assistance, with correlation IDs across API and background work.
- **REQ-037 — Sensitive data protection in logs:** Logs exclude credentials, tokens, document contents, raw prompts/extracted text, and unnecessary financial/member details. Tenant-identifiable log access and exports are restricted and audited under a defined retention policy.
- **REQ-038 — Audit separation (future):** A durable accounting audit trail is deferred beyond V1. Operational troubleshooting logs remain in V1 and are not treated as an accounting audit trail.

## Quality and automated verification

- **REQ-072 — Automated testing:** Every phase must include automated tests at the appropriate layers. Unit tests cover deterministic domain and application rules, including balanced journal construction, amount precision/rounding, financial-year constraints, account mapping, and permission decisions. Integration tests use PostgreSQL to verify migrations, constraints, transaction boundaries, tenant isolation/RLS, and each service's database ownership. Contract tests verify versioned gateway-to-service and service-to-service APIs/events. End-to-end tests cover the phase's highest-risk user journeys. Tests run in CI for every pull request; a failing build or required test blocks merge. Do not impose a numeric coverage threshold in V1; require tests for changed business rules and security boundaries.

## Reports and exports

See [statutory reports and export specifications](reports-exports.md) for the report catalogue and report-specific capture dependencies.

- **REQ-040 — Comparative years:** Each financial report provides Current Year and Previous Year comparative values where source data is available. V1 previous-year values come from imported transaction rows; reports label imported history and do not imply those records were entered contemporaneously.
- **REQ-055 — Historical comparative imports:** Provide a controlled import of prior-year or optional current-FY historical transactions with date, income/expense/transfer type, amount, description, account allocation(s), and cash/bank account. Evidence files and external references are not required in the import. Imported history records its source and batch and is identified as imported in reports.
- **REQ-056 — Historical import validation:** Show invalid rows in the UI and allow them to be exported for correction and re-upload. Valid rows can proceed independently. Check imported control totals for income, expense, cash/bank opening and closing balances, and balanced debits/credits. If no previous-year data is imported, show Unavailable; if the tenant commenced in that FY, show Not Applicable.
- **REQ-041 — Initial report footer:** V1 includes the initially agreed printable sign-off fields and report/period identity. Additional trustee/CA fields can be added in a later report revision; they are not a V1 blocker.
- **REQ-042 — Exports:** Financial reports export to Excel and A4-printable PDF, with consistent totals and versioned templates.
- **REQ-043 — Basic report integrity:** Basic reports use posted journal lines only, remain tenant-scoped, and exclude transfers, opening balances, and other non-income/non-expense movements from income/expense totals.
- **REQ-044 — Schedule VII-A (deferred):** Annual statutory budget and reminder are outside V1 basic reporting.
- **REQ-045 — Statutory statements (deferred):** Schedule VIII, IX, IX-A/B/C/D are outside V1 basic reporting and require a later approved scope decision.
- **REQ-046 — Schedule IX-C duplicate claim control (deferred):** Contribution deductions and the Trustee Declaration are outside V1.
- **REQ-047 — Schedule IX-D metadata (deferred):** Statutory tax-filing metadata outputs are outside V1; restricted data collection should not be implemented until a specific need is approved.
- **REQ-048 — Pre-audit diagnostics (deferred):** Rule 19 and related legal diagnostics are outside V1 basic reporting.

- **REQ-049 — Trustee register:** Maintain trustees separately from managing committee appointments, with effective dates and restricted tax identifiers needed by report generation. Reports use the trustee set applicable to the report period and allow selection of required signatories.
- **REQ-050 — Editable report templates (deferred):** A customer-facing template editor is outside V1 basic reporting. V1 uses a controlled report layout; any later template editor must version layouts separately from calculations and account mappings.



- **REQ-051 — SaaS client administration:** Product-company administrators have a separate admin module to create Trust/Society tenants, provision and manage initial tenant-user access, and disable tenants. Reactivation behavior, subscription/billing features, and support workflow remain to be confirmed. Product Admin does not access Accounting data.
- **REQ-052 — Admin boundary:** Product-company administration is not a tenant access level. Tenant users cannot access the product-company admin module. Routine platform administration does not grant access to tenant accounting records; any exceptional support access must be separately authorized, time-limited, and audited.
