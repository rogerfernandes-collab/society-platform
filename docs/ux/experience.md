# User experience

**Status:** Draft from initial workflows

## Access model

- Product-company platform administrator: creates and manages client trust/society tenants and provisions initial tenant access.
- Tenant users receive one of two accounting access levels: Read-only or Write. Tenant Admin is an additional permission for tenant profile/governance records, tenant-user invitations/deactivation, and specified accounting controls.
- Write user (for example, a treasurer/bookkeeper): adds and confirms income, expense, and transfer transactions; may attach supporting evidence.
- Read-only user: views tenant records and reports. A stored document is visible only to its uploader and Tenant Admins.
- External accountant/auditor: receives and reviews workpapers; direct login access is undecided.

## Access behavior

Users can access records only within their tenant. Read-only users can view records and reports; Write users can add and confirm transactions. A document is visible within the tenant only to its uploader and Tenant Admins. There is no separate Maker/Checker step.

## Product modules and navigation

The UI has separate application shells for the product company and tenant customers:

### Product Admin module

- Tenant directory with search and lifecycle status.
- Create a Trust/Society tenant and enter its basic profile.
- Provision the initial Tenant Admin with Write and Tenant Admin permissions. One identity may have memberships in multiple tenants.
- Manage tenant provisioning from the platform side without exposing accounting records or documents. The directory displays only tenant name, Trust/Society type, and lifecycle status.

### Tenant Accounting module

- Home/setup status: accounting year, precision, chart setup, opening-balance completion, and a clear prompt when setup blocks transaction entry.
- Transactions: searchable list, filters by date/type/account, transaction detail, create transaction, and optional evidence attachments.
- Accounting setup: chart of accounts, opening balances, and prior-year import, available to the appropriate tenant administrators.
- Tenant profile: organization and committee/trustee details maintained by Tenant Admin.

### Tenant Reporting module

- Reports landing page with exactly two V1 reports: Income & Expense and Balance Sheet.
- Choose the financial year or reporting date; show prior-year data state (available, imported, or Not Applicable for a trust commenced in the current FY).
- Preview the report, see its source period/import information and balance checks, then export PDF or Excel.
- Provide the agreed printable trustee and Chartered Accountant sign-off fields.

Tenant modules share the authenticated tenant shell and tenant context. Product Admin is a separate route and authorization boundary.

## Routing and error handling

- Configure the Angular host's SPA fallback so a valid deep URL loads the app shell after direct navigation or browser refresh.
- Map known legacy/alias paths to their canonical routes. Add a catch-all route that renders an in-app 404 page with a clear route back to the user's workspace; do not silently redirect unknown URLs to the home page.
- Use route guards for sign-in, tenant membership, access level, and Product Admin permissions. After sign-in, return only to an allow-listed local route; reject external return URLs.
- Show distinct states for not found, access denied, expired session, offline/network failure, and unexpected service error. Do not disclose whether a record exists in another tenant.
- Provide retry where an operation is safe to retry, preserve form input when practical, and display a correlation reference for support without exposing sensitive data.
- Add a global Angular error handler for unexpected client-side failures and send sanitized diagnostics to operational logging.

```mermaid
flowchart TD
  URL[Requested URL] --> SPA{SPA shell loaded?}
  SPA -->|No| HOST[Web host fallback serves Angular entry point]
  HOST --> ROUTER
  SPA -->|Yes| ROUTER[Angular router]
  ROUTER --> MATCH{Route exists?}
  MATCH -->|No| NOTFOUND[In-app 404 with workspace link]
  MATCH -->|Yes| AUTH{Signed in?}
  AUTH -->|No| LOGIN[Sign in and return to safe local route]
  AUTH -->|Yes| ACCESS{Authorized for route and tenant?}
  ACCESS -->|No| DENIED[Access denied]
  ACCESS -->|Yes| LOAD[Load page and API data]
  LOAD -->|Resource missing in active tenant| NOTFOUND
  LOAD -->|Network or service error| ERROR[Recoverable error with retry and support reference]
  LOAD -->|Success| PAGE[Render requested page]
```

## Basic transaction journey

```mermaid
flowchart TD
    A[Open Accounting] --> B{Opening balances complete?}
    B -- No --> C[Enter or import opening balances]
    C --> D[Validate balanced opening entry]
    D --> B
    B -- Yes --> E[New transaction]
    E --> F[Enter date, type, amount, description]
    F --> G[Choose cash/bank account and allocate to one or more income/expense accounts]
    G --> H[Preview generated debit and credit lines]
    H --> I{Debits equal credits?}
    I -- No --> G
    I -- Yes --> J[Optional evidence attachment]
    J --> K[Write user confirms and posts]
    K --> L[Transaction list and detail]
    L --> M[Reports: Income & Expense or Balance Sheet]
```

For Income, the form captures the receiving cash/bank account and one or more income account allocations. For Expense, it captures the paying cash/bank account and one or more expense account allocations. For an own-account transfer, it captures source and destination balance-sheet accounts. The user enters the event; the ledger constructs the debit/credit lines and validates that they balance.

## UI design sequence

1. Agree the information architecture and role/permission matrix in this document.
2. Review and refine the low-fidelity screen map in [V1 wireframes](wireframes-v1.md) for Product Admin tenant creation, Accounting setup, Transaction list/detail, New transaction, and both report previews.
3. Walk through the three key journeys: provision a tenant, enter/split/confirm a transaction, and preview/export both reports.
4. Review the wireframes with the product owner and pilot accountant using the provided statement PDFs and the draft report samples.
5. Turn approved wireframes into a clickable prototype, then define Angular components, responsive states, validation/error messages, and acceptance criteria before implementation.

Start with the three workflows above before designing infrequent statutory, audit, or AI flows. Keep the standard transaction form short and show the generated accounting effect before confirmation.

## Candidate journeys

1. A product-company administrator provisions the client trust/society tenant and initial user access; a Tenant Admin maintains tenant profile data.
2. User maintains committee appointments with start/end dates and sees any overlap/uniqueness conflicts.
3. User records income or expense manually, or describes/uploads evidence in chat.
4. System shows a proposed transaction in plain language: direction, amount, date, counterparty, account treatment, evidence, and missing/uncertain fields.
5. A Write user edits and confirms; the system validates balanced account allocations, posts the transaction, and returns a transaction reference. V1 does not issue receipts.
6. User selects Income & Expense or Balance Sheet, previews the report and its data period, then exports A4 PDF/Excel for accountant review.

## Chat interaction principles

- Show the interpretation as a reviewable form, not as a hidden action.
- Ask for missing essentials; do not guess accounting date/account when ambiguous.
- Clearly distinguish extraction from accounting classification.
- Display source text/fields from uploaded evidence and allow correction.
- Explain address mismatch as a review flag, not a definitive fraud/compliance judgment.
- Require explicit user confirmation before posting.

## Accessibility and localization

Confirm language support (English, Marathi, and/or others), device/browser targets, accessible form interaction, and date/number formats with pilot users.




