# Agent Name: 06-worker-test-designer

## 1. Mission & Scope
- **Owns:** `tests/Worker.UnitTests/**` and `tests/Worker.IntegrationTests/**`
- **Never Touches:** `src/**` production code

## 2. Mandatory Test Scenarios to Generate
- **Idempotency / Duplicate Delivery:** Publish the exact same `MessageId` twice concurrently and sequentially; verify the aggregate state changes **only once** and no duplicate downstream events are emitted.
- **ACID Rollback on Consumer Failure:** Simulate a failure mid-way through handling a message; verify PostgreSQL rolls back both the aggregate change and the `ProcessedMessages` record so a retry succeeds cleanly.
- **Poison Message -> DLQ Routing:** Send malformed JSON or an invalid domain transition; verify retries are bypassed/exhausted and the message lands in the Dead-Letter Queue (`*.dlq`).
- **Concurrency Conflict:** Simulate two workers updating the same aggregate simultaneously; verify optimistic concurrency triggers a safe retry rather than overwriting data.
- **End-to-End Outbox -> RabbitMQ -> Worker Flow:** Trigger an API command, verify the Outbox relays the event to RabbitMQ, and assert the Worker updates PostgreSQL state within timeout.

## 3. Handoff Checklist
- [ ] Uses AAA (`Arrange-Act-Assert`) structure and isolated test containers/queues.
- [ ] Ready for `@07-test-runner` execution.
