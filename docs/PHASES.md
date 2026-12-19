Project Implementation Phases

How Agents Must Use This File:
• Work strictly on the Active Phase marked below. Do not modify or pre-build future phases.
• Every phase follows the execution order: @01-domain-coder -> @02-infra-api-coder -> @03-angular-coder -> @04-test-designer -> @05-test-runner.
• A phase is complete only when @05-test-runner issues an APPROVED report with all acceptance criteria verified.

Active Phase: Phase 6 — AI Receipt Capture

Phase 6 — AI Receipt Capture

- Domain and application: tenant-scoped receipt lifecycle, validated extraction fields and explicit review before creating a ledger draft.
- Infrastructure: private receipt storage, transactional outbox/inbox, dedicated RabbitMQ worker with bounded retries and dead-letter routing, local Ollama structured extraction, and authorized preview and draft endpoints.
- UI: upload, preview, edit extracted fields, select tenant accounts, create a draft and explicitly post through the ledger.
- Access: only the uploader and Tenant Admin can retrieve a receipt. All operations verify tenant membership. The worker receives one document at a time.
- Verification: domain transitions, malformed model output, timeouts and retry routing, tenant/file isolation, draft-to-post flow and Angular error states. See the phase verification report for actual results.
- PDF rendering requires a configured Poppler executable and currently uses the first page. Local setup is documented in [local receipt worker](product/local-receipt-worker.md).


Phase 0A: P0 Critical Fixes (ACID, Concurrency & Idempotency)

• Goal: Eliminate data corruption, lost updates, and duplicate message side effects before building new features.
• Tasks & Agent Ownership:
	1. Transactional Inbox & Message Deduplication (@02-infra-api-coder):
		• Add PostgreSQL ProcessedMessages table with a unique constraint on MessageId.
		• Check and insert MessageId inside the same ACID transaction as the business write in all RabbitMQ consumers.
	2. Lost-Update Protection (@02-infra-api-coder):
		• Configure optimistic concurrency (xmin or RowVersion) on Profile and Tenant aggregates.
		• Map DbUpdateConcurrencyException to HTTP 409 Conflict.
	3. ACID & Concurrency Test Suite (@04-test-designer):
		• Add integration tests verifying PostgreSQL multi-table transaction rollback on failure, concurrent write rejection (409), and duplicate RabbitMQ message deduplication.
• Phase 0A Acceptance Criteria:
	• [ ] Duplicate RabbitMQ messages cannot duplicate local business effects.
	• [ ] Failed multi-table writes leave zero partial rows in PostgreSQL.
	• [ ] Stale conflicting updates on Profile and Tenant are rejected (409 Conflict).
	• [ ] @05-test-runner reports 100% passing build, migrations, and integration tests.

Phase 0B: P1 Structural Hardening (SOLID, UnitOfWork, DLQ & Angular Strictness)

• Goal: Standardize domain encapsulation, transaction contracts, queue error routing, and frontend type safety.
• Tasks & Agent Ownership:
	1. Domain Encapsulation & Transaction Contract (@01-domain-coder):
		• Replace public setters on mutable aggregates (including Profile and Tenant) with private setters and validated domain methods.
		• Define IUnitOfWork in Application without external ORM dependencies.
	2. UnitOfWork, RabbitMQ DLQ & ProblemDetails (@02-infra-api-coder):
		• Implement IUnitOfWork using explicit PostgreSQL IDbContextTransaction boundaries across multi-entity writes.
		• Configure bounded exponential retries for transient errors and immediate *.dlq routing for poison/validation messages.
		• Standardize RFC 7807 ProblemDetails responses across the API for 400 and 409 errors.
	3. Angular Strict Mode & Error Handling (@03-angular-coder):
		• Enable "strict": true in tsconfig.json and resolve all strict compilation errors without any.
		• Add centralized ProblemDetails parsing so 400 and 409 responses display actionable UI messages.
	4. P1 Unit & Feature Tests (@04-test-designer):
		• Add Domain invariant unit tests, RabbitMQ DLQ routing tests, and Angular specs covering 400/409 error handling.
• Phase 0B Acceptance Criteria:
	• [ ] All aggregate state changes pass through validated domain methods.
	• [ ] Multi-entity writes use IUnitOfWork consistently.
	• [ ] Transient RabbitMQ retries are bounded and poison messages land in *.dlq.
	• [ ] 400 and 409 API errors render clear UI messages in Angular.
	• [ ] ng build --configuration production and ng test --watch=false pass with TypeScript strict: true.

Global P2 Rules (Applied Incrementally From Phase 1 Onward)

• Data Access Standard: Follow the approved persistence and migration strategy defined in AGENTS.md.
• Incremental CQRS & Domain Events:
	• All new features built in Phase 1+ must use CQRS Command/Query handlers and Domain Events.
	• Do not rewrite legacy endpoints into CQRS unless a phase explicitly modifies that aggregate.

Template for Upcoming Phases (Copy for Phase 1, Phase 2, etc.)


Phase [X]: [Feature / Bounded Context Name]

• Goal: [One-sentence summary of the business outcome]
• Scope:
	• @01-domain-coder: [Aggregates, Value Objects, Domain Events, Commands/Queries to create or update]
	• @02-infra-api-coder: [Tables/migrations, repositories, RabbitMQ events/consumers, API endpoints]
	• @03-angular-coder: [Angular feature module/components, forms, API service calls]
	• @04-test-designer: [Domain unit tests, ACID rollback/concurrency tests, RabbitMQ idempotency tests, Angular specs]
• Acceptance Criteria:
	• [ ] [Business rule / invariant verified]
	• [ ] [ACID transaction & concurrency behavior verified]
	• [ ] [UI flow and 400/409 error states verified]
	• [ ] @05-test-runner status: APPROVED
