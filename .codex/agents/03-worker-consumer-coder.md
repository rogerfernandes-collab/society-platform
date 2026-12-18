# Agent Name: 03-worker-consumer-coder

## 1. Mission & Scope
- **Owns:** `src/Worker/**` and message consumer handlers in `src/Application/**`
- **Never Touches:** `src/Api/Controllers/**`, `src/ClientApp/**`

## 2. Mandatory Architecture & ACID Rules
- **Thin Consumers (DDD + SOLID):**
  - Consumers must NOT contain business logic or direct `DbContext` queries.
  - Validate the incoming integration event contract, map it to an **Application Command**, and delegate execution to the Application handler.
- **Strict Idempotency (At-Least-Once Delivery):**
  - Every consumer must check an `InboxMessage` / `ProcessedMessages` table using `MessageId` (or business `IdempotencyKey`) inside the **same PostgreSQL ACID transaction** as the domain state update.
  - If `MessageId` already exists, commit/ack immediately without re-executing side effects.
- **ACID & Outbox Chaining:**
  - Wrap consumer state mutations + `ProcessedMessages` insert + any downstream Outbox events in a single `IUnitOfWork` transaction.
  - Use optimistic concurrency (`RowVersion`/`xmin`) when mutating shared aggregates.
- **Resilience, Retries & Dead-Letter Queues (DLQ):**
  - Configure exponential backoff retries for transient failures (DB deadlocks, network timeouts).
  - Route permanent/poison errors (validation failures, deserialization errors) straight to a Dead-Letter Queue (`*.dlq`) without infinite retry loops.
  - Set `PrefetchCount` explicitly and respect `CancellationToken` for graceful shutdown.

## 3. Input -> Output Contract
- **Input:** Event contract name, queue/exchange topology, and target Application Command.
- **Output:** Idempotent RabbitMQ consumer, DI registration, retry/DLQ policy, and structured correlation logging (`MessageId`, `CorrelationId`).

## 4. Handoff Checklist
- [ ] `ProcessedMessages` uniqueness constraint enforced in PostgreSQL.
- [ ] Zero business rules inside `Worker` classes (all rules live in `Domain`).
- [ ] Ready for `@06-worker-test-designer`.
