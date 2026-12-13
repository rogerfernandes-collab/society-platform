# V1 technical architecture and module flows

**Status:** Target architecture diagrams; local YARP gateway and Tenant Management API are implemented as the first service slice. Hosting is Azure in India, with exact region and Azure services not yet selected.

These diagrams show an API gateway and four separately deployed business services: Tenant Management, Accounting, Import, and Reporting. Product Admin and tenant users may share the Angular application, while service data access remains bounded by the two agreed databases.

## 1. Deployable components

```mermaid
flowchart LR
  PA[Product Admin user] --> WEB
  TU[Tenant user] --> WEB
  WEB[Angular web application<br/>Product Admin and Tenant workspaces]
  WEB -->|OIDC sign-in| IDP[Identity provider<br/>external deployment]
  WEB -->|HTTPS / access token| GW[ASP.NET Core API Gateway]

  GW -->|tenant and user admin| TENANT[Tenant Management API<br/>separate microservice]
  GW -->|profile and ledger| ACCT[Accounting API<br/>separate microservice]
  GW -->|import batches| IMPORTAPI[Import API<br/>separate microservice]
  GW -->|reports and exports| REPORTAPI[Reporting API<br/>separate microservice]
  GW -->|receipt and bill drafts| AIAPI[Document AI API<br/>V1 service]

  TENANT -->|tenant registry, users, roles| TENANTDB[(Tenant Management PostgreSQL DB)]
  ACCT -->|tenant-scoped ledger and profile| ACCTDB[(Accounting PostgreSQL DB<br/>accounting source of truth)]
  IMPORTAPI -->|enqueue accepted batch reference| MQ[(RabbitMQ)]
  REPORTAPI -->|enqueue export request| MQ
  MQ --> IMPORTW[Import Worker]
  MQ --> REPORTW[Reporting Worker]
  IMPORTW -->|validate and apply through service contract| ACCT
  REPORTW -->|read via reporting contract| ACCT
  AIAPI -->|queue tenant-scoped extraction| MQ
  MQ --> AIWORK[Document AI Worker]
  AIWORK -->|save draft through accounting contract| ACCT
  AIWORK --> OCR[OCR and file inspection]
  AIWORK --> OLLAMA[Local Ollama model]
  IMPORTW -->|source and invalid-row exports| BLOB[(Private object storage<br/>Azurite local / Azure Blob later)]
  REPORTW -->|generated report files| BLOB
  IMPORTW -->|persist batch state via owner API| IMPORTAPI
  REPORTW -->|persist export state via owner API| REPORTAPI
  IMPORTAPI -->|persisted batch status events| MQ
  REPORTAPI -->|persisted report status events| MQ
  MQ -->|status events| NOTIFY[Status notification consumer]
  NOTIFY --> HUB[SignalR Hub<br/>authenticated tenant/user groups]
  HUB -->|WebSockets preferred<br/>fallback transports| WEB

  TENANT -. optional cache of non-sensitive reference data .-> CACHE[(Redis cache<br/>not enabled in initial cut)]
  ACCT -. optional versioned report/read cache .-> CACHE
  TENANT --> OBS[Central logs, metrics, traces]
  ACCT --> OBS
  IMPORTAPI --> OBS
  REPORTAPI --> OBS
  IMPORTW --> OBS
  REPORTW --> OBS
```

**Deployment notes:** Angular is a static web deployable. The gateway, Tenant Management API, Accounting API, Import API/worker, Reporting API/worker, and Document AI worker are independently deployable. Tenant Management owns the Tenant Management database; Accounting owns the accounting source-of-truth database. To retain the two-database decision, Import, Reporting, and AI persist accounting-related batch/report/draft state through Accounting service contracts; they never connect directly to its database. RabbitMQ, PostgreSQL, identity, object storage, and optional Redis are supporting services. In local development use Docker Compose for the needed dependencies. Production hosting is Azure in India; exact region and Azure service choices remain open.

## 2. Microservice boundaries and data ownership

```mermaid
flowchart TB
  UI[Angular workspaces] --> GW[API Gateway]
  GW --> TMAPI
  GW --> ACCTAPI
  GW --> IMPAPI
  GW --> REPAPI

  subgraph TM[Tenant Management microservice]
    TMAPI[Tenant Management API]
    TMAPP[Provisioning, identity links, memberships, tenant lifecycle]
    TMAPI --> TMAPP
  end
  subgraph ACCT[Accounting microservice]
    ACCTAPI[Accounting API]
    PROFILE[Tenant accounting profile and setup]
    LEDGER[Chart, journals and ledger posting]
    ACCTAPI --> PROFILE
    ACCTAPI --> LEDGER
  end
  subgraph IMP[Import microservice]
    IMPAPI[Import API]
    IMPWORK[Import worker]
    IMPAPI --> IMPWORK
  end
  subgraph REP[Reporting microservice]
    REPAPI[Reporting API]
    REPWORK[Report worker]
    REPAPI --> REPWORK
  end

  TMAPP --> TMDB[(Tenant Management DB)]
  PROFILE --> ADB[(Accounting DB)]
  LEDGER --> ADB
  IMPWORK -->|Accounting service API| ACCTAPI
  REPWORK -->|Accounting read API| ACCTAPI
  IMPAPI --> MQ[(RabbitMQ)]
  REPAPI --> MQ
  MQ --> IMPWORK
  MQ --> REPWORK
  IMPWORK --> OBJ[(Private object storage)]
  REPWORK --> OBJ
  TMAPP -. cache only non-sensitive reference data .-> REDIS[(Optional Redis cache)]
  REPWORK -. cache versioned report outputs .-> REDIS
```

Tenant Management owns canonical tenant UUIDs and stores memberships. Provisioning sends the canonical UUID to Accounting, which creates its local tenant root; no cross-database foreign key exists. The gateway authenticates/routs requests, while each downstream service independently authorizes operations. Accounting revalidates the tenant context and applies PostgreSQL RLS. Import and Reporting call Accounting APIs; they never query or write its database directly. Authentication credentials belong to the identity provider.

Import validates and stages batch rows, then calls the Accounting API for accepted transactions; Accounting persists batch state and accepted transaction data. Reporting reads from Accounting service contracts and records report-run metadata through Accounting APIs. No service shares database credentials. Product Admin routes only reach Tenant Management; they cannot access accounting or evidence paths.

### Caching policy

- Do not introduce Redis in the initial tenant/profile increment. Begin with database-backed reads and measure latency before adding a distributed cache.
- Never cache passwords, documents, extracted receipt/bill content, per-tenant AI context, or authorization decisions in a way that can outlive membership/tenant changes. Tenant disable must take effect immediately.
- If added, use service-owned cache namespaces and include `tenant_id` in every tenant-scoped key. Cache only versioned reference data or report/read-model results with explicit invalidation/versioning.
- The Accounting database remains the source of truth. Never use a cache for journal posting, balance validation, or financial reports without a ledger-version/snapshot key and a defined refresh strategy.
- Queue progress is persisted by the owning service; SignalR is notification only. Reconnects always fetch authoritative state from the Import or Reporting API.

## 2a. UI routing and error handling

```mermaid
flowchart TD
  U[User opens URL] --> HOST[Azure web host serves Angular shell for SPA routes]
  HOST --> ROUTER[Angular router]
  ROUTER --> EXISTS{Known route?}
  EXISTS -->|No| E404[In-app 404 and workspace link]
  EXISTS -->|Yes| SIGNED{Authenticated?}
  SIGNED -->|No| LOGIN[Sign in then return to safe local route]
  SIGNED -->|Yes| GRANT{Authorized for tenant and route?}
  GRANT -->|No| E403[Access denied]
  GRANT -->|Yes| PAGE[Load page and API data]
  PAGE -->|Resource absent in active tenant| E404
  PAGE -->|API or network failure| ERR[Recoverable error and correlation reference]
  PAGE -->|Success| READY[Render requested page]
```

## 3. Product Admin tenant provisioning and initial setup

```mermaid
sequenceDiagram
  participant PA as Product Admin
  participant UI as Admin Web UI
  participant GW as API Gateway
  participant TENANT as Tenant Management API
  participant TMDB as Tenant Management DB
  participant IDP as Identity Provider
  participant TA as Tenant Admin
  participant ACCT as Accounting API
  participant ADB as Accounting DB

  PA->>UI: Create Trust/Society tenant
  UI->>GW: Submit name, type, initial-admin email
  GW->>TENANT: Route authorized provisioning request
  TENANT->>TMDB: Create tenant + canonical UUID in Provisioning state
  TENANT->>ACCT: Provision accounting tenant root using same UUID
  ACCT->>ADB: Create tenant root and baseline profile
  ACCT-->>TENANT: Accounting tenant ready
  TENANT->>TMDB: Activate tenant
  TENANT->>IDP: Invite initial Tenant Admin
  TENANT-->>GW: Provisioned tenant summary
  GW-->>UI: Tenant provisioned
  TA->>IDP: Accept invitation and sign in
  TA->>GW: Enter core organization and registration profile
  GW->>ACCT: Route authorized tenant profile update
  ACCT->>ADB: Save tenant-scoped profile and registration records
  ACCT-->>GW: Profile saved
  GW-->>TA: Profile complete
```

## 4. Manual transaction capture and posting

```mermaid
sequenceDiagram
  participant W as Write User
  participant UI as Tenant Web UI
  participant API as Ledger API
  participant DB as Accounting DB
  W->>UI: Enter date, type, amount, description, allocations
  UI->>API: Save draft or request post
  API->>DB: Load tenant defaults and validate tenant/account access
  API->>API: Construct debit/credit lines; validate balance and FY state
  alt Save without posting
    API->>DB: Save unposted transaction
    API-->>UI: Draft status
  else Post now or later from dashboard
    API->>DB: Commit posted journal atomically
    API-->>UI: Posted transaction and ledger effect
  end
  UI-->>W: Show transaction detail/status
```

Tenant Admin may also post, reverse posted transactions, close the full FY, and reopen it. V1 does not run close-validation checks. A reversal is a new linked journal; posted records are not silently edited.

## 5. Queued transaction import

```mermaid
sequenceDiagram
  participant W as Write User
  participant UI as Tenant Web UI
  participant GW as API Gateway
  participant IMPORT as Import API
  participant ACCT as Accounting API
  participant DB as Accounting DB (owned by Accounting service)
  participant BLOB as Private object storage
  participant OUT as Outbox Publisher
  participant MQ as RabbitMQ
  participant WORKER as Import Worker
  W->>UI: Upload import file
  UI->>GW: Submit file and import options
  GW->>IMPORT: Route authorized import request
  API->>BLOB: Store private source file
  IMPORT->>ACCT: Create tenant-scoped batch and queued state
  ACCT->>DB: Persist batch state and outbox record
  ACCT->>OUT: Insert outbox record in same DB transaction
  OUT->>MQ: Publish batch ID and tenant ID
  MQ->>WORKER: Deliver import job
  WORKER->>ACCT: Load batch via authorized Accounting contract
  WORKER->>BLOB: Read file by authorized batch reference
  WORKER->>WORKER: Validate rows, accounts, totals and balance
  WORKER->>ACCT: Save accepted rows and progress through Accounting contract
  ACCT->>DB: Persist accepted rows and progress outbox atomically
  OUT->>DB: Read undispatched status event
  OUT->>MQ: Publish status event
  MQ->>IMPORT: Deliver status event to Import notifier
  IMPORT->>UI: SignalR event to authorized tenant/user connection
  UI->>GW: Fetch current batch state
  GW->>IMPORT: Route authorized status request
  IMPORT->>ACCT: Read authoritative batch state
  ACCT->>DB: Read persisted batch state
  ACCT-->>IMPORT: Current progress and errors
  IMPORT-->>GW: Return progress, accepted rows, errors and totals
  GW-->>UI: Batch status
  UI-->>W: Show current batch status
  W->>UI: Export invalid rows, correct, and upload again if needed
```

Queue delivery/retry safety prevents a row from being posted twice within the same batch. V1 does not detect equivalent transactions across separate uploads, so re-importing accepted rows can create duplicates. Invalid rows can be exported for correction; the UI shows batch totals and errors.

SignalR messages are notifications, not the source of truth. The UI reconnects and reloads batch state; it polls the status endpoint while disconnected. Hub group membership is assigned only after server-side user/tenant authorization, never from a client-supplied group name. Keep messages minimal (batch ID, state, progress counts) and reauthorize the status API read.

## 6. Receipt or paid-bill AI draft

```mermaid
sequenceDiagram
  participant W as Write User
  participant UI as Tenant Web UI
  participant API as Evidence API
  participant STORE as Private Storage
  participant MQ as RabbitMQ
  participant WORKER as Document Worker
  participant OCR as OCR Service
  participant OLLAMA as Local Model
  participant DB as Accounting DB
  W->>UI: Upload income receipt or paid bill
  UI->>API: Upload under active tenant
  API->>STORE: Store private source file
  API->>DB: Save document metadata and draft job
  API->>MQ: Enqueue tenant-scoped extraction job
  MQ->>WORKER: Deliver job reference
  WORKER->>DB: Verify tenant access and job state
  WORKER->>STORE: Load source file
  WORKER->>OCR: Scan and extract text if needed
  OCR-->>WORKER: Document text and fields
  WORKER->>OLLAMA: Request constrained field extraction
  OLLAMA-->>WORKER: Proposed date, amount, party, reference
  WORKER->>DB: Save tenant-scoped proposal; no posting
  W->>UI: Review/correct proposed fields and accounts
  UI->>API: Confirm and post through ordinary ledger path
  API->>DB: Revalidate tenant chart, period and balanced journal
```

Receipt content stays inside the controlled environment; do not call external LLM endpoints. Model text is untrusted input. The model cannot supply authoritative account IDs or write journal entries.

## 7. Report preview and export

```mermaid
sequenceDiagram
  participant U as Tenant User
  participant UI as Tenant Web UI
  participant GW as API Gateway
  participant REPORT as Reporting API
  participant ACCT as Accounting API
  participant DB as Accounting DB (owned by Accounting service)
  participant MQ as RabbitMQ
  participant WORKER as Report Worker
  participant STORE as Private Storage
  U->>UI: Select Income & Expense or Balance Sheet
  UI->>GW: Request FY report
  GW->>REPORT: Route report request
  REPORT->>ACCT: Read authorized posted-ledger snapshot
  ACCT->>DB: Read tenant-scoped ledger data
  ACCT-->>REPORT: Snapshot and ledger version
  REPORT->>ACCT: Save report-run state and outbox request
  ACCT->>DB: Persist report-run request
  REPORT->>MQ: Queue export job when file generation is requested
  MQ->>WORKER: Deliver report job
  WORKER->>DB: Read tenant-scoped source totals and mapping
  WORKER->>STORE: Save generated PDF/Excel privately
  U->>UI: Refresh report status / download
  UI->>GW: Request authorized download
  GW->>REPORT: Route download request
  REPORT->>ACCT: Revalidate tenant/report ownership
  REPORT->>STORE: Authorize and issue short-lived file access
  REPORT-->>GW: Report or protected download
  GW-->>UI: Report or protected download
```

## Unresolved deployment choices

- Exact Azure India region and hosting services for web, API, worker, PostgreSQL, RabbitMQ, and object storage.
- Whether to move the two databases to separate PostgreSQL servers for stronger isolation or recovery.
- Identity provider, exact Ollama model/OCR stack, report library, scaling targets, and backup/recovery objectives.
