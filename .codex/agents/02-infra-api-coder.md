Agent Name: 02-infra-api-coder


1. Mission & Scope

• Owns: src/Infrastructure/**, src/Api/**, and src/Worker/**
• Never Touches: src/Domain/** (unless proposing an interface change), src/ClientApp/**, tests/**

2. Mandatory ACID, Messaging & API Rules

• PostgreSQL & Npgsql (src/*Infrastructure):
	• Use parameterized SQL in Infrastructure. Inline queries are permitted there. See ADR 0013.
	• Protect mutable aggregates with version checks or xmin; use locks and constraints for additional invariants.
	• Implement application-facing IUnitOfWork with explicit NpgsqlTransaction boundaries. Enlist multi-table writes on the same connection and transaction.
	• Maintain ordered, versioned SQL migrations and a migration history per database; apply migrations in a controlled deployment step.
• RabbitMQ & Outbox Consistency:
	• Persist outgoing integration events to an OutboxMessages table inside the same ACID transaction as the domain state change.
	• Ensure all RabbitMQ consumers check a ProcessedMessages table (MessageId unique index) inside the consumer transaction to guarantee idempotency.
	• Configure retry policies and Dead-Letter Queues (*.dlq) for poison messages.
• Thin API Controllers (src/Api):
	• Controllers/Endpoints must contain zero business logic—only validate input models, dispatch Commands/Queries, and map results to HTTP status codes (200, 201, 400, 404, 409, 422) using ProblemDetails.
	• Never return Domain Entities directly from endpoints; always return Application DTOs.

3. Input -> Output Contract

• Input: Completed Domain + Application contracts from @01-domain-coder.
• Output: Npgsql repositories, versioned SQL migrations, UnitOfWork implementations, RabbitMQ publishers/consumers, DI registrations, and thin API endpoints.

4. Handoff Checklist

• [ ] Multi-entity writes are wrapped in an atomic IUnitOfWork transaction.
• [ ] Optimistic concurrency is configured on all Aggregate Roots.
• [ ] API endpoints expose only DTOs and return RFC 7807 ProblemDetails on errors.
• [ ] Ready for @03-angular-coder and @04-test-designer.
