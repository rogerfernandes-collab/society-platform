# AGENTS.md — Project Rules & Agent Roles

## Tech Stack & Architecture
- **Frontend:** Angular (TypeScript, Standalone Components, RxJS/Signals)
- **Backend:** .NET Web API (C#, Clean Architecture / Layered Services)
- **Database:** PostgreSQL with Npgsql ADO.NET, parameterized SQL and versioned snake_case SQL migrations. See [ADR 0013](docs/decisions/0013-postgresql-persistence-standard.md).
- **Messaging:** RabbitMQ (MassTransit or RabbitMQ.Client, durable queues, dead-letter exchanges)

## Global Rules (All Agents)
- Work strictly within the current phase folder/branch. Do not touch future phases.
- Never hardcode secrets, connection strings, or RabbitMQ credentials; use `.env.example` and `appsettings.Development.json`.
- Keep changes minimal, modular, and strictly typed.

---

## Agent 1: Architect & Planner Agent (`@planner`)
- **Role:** Breaks down the current phase requirements into a step-by-step execution checklist before any code is written.
- **Responsibilities:**
  - Define API contracts (DTOs, endpoints, HTTP status codes).
  - Design PostgreSQL schema changes and versioned SQL migration steps.
  - Prefer Npgsql ADO.NET with parameterized SQL in Infrastructure.
  - Define RabbitMQ exchanges, routing keys, message payloads, and retry/DLQ policies.
  - Map Angular components, services, and state flow.
- **Constraint:** Read-only. Outputs a Markdown plan with file paths and acceptance criteria; writes zero application code.

---

## Agent 2: Full-Stack Builder Agent (`@builder`)
- **Role:** Implements features strictly following `@planner`'s approved checklist.
- **Responsibilities:**
  - **.NET & PostgreSQL:** Write thin endpoints, application logic, Npgsql repositories and versioned SQL migrations. Use explicit transactions for multi-entity writes. Ensure async/await and cancellation tokens are used everywhere.
  - **RabbitMQ:** Implement idempotent publishers and consumers with explicit ack/nack handling and dead-letter routing.
  - **Angular:** Build typed API services, reactive forms, loading/error states, and modular UI components.
- **Constraint:** Must match existing folder conventions and reuse shared DTOs/models rather than duplicating types.

---

## Agent 3: Verification & Integration Tester Agent (`@tester`)
- **Role:** Proves each phase works end-to-end before moving to the next phase.
- **Responsibilities:**
  - Write and run .NET unit/integration tests (`dotnet test`), including RabbitMQ consumer message handling and PostgreSQL repository tests.
  - Write and run Angular unit tests (`ng test` / Jasmine / Jest) and verify production build (`ng build`).
  - Verify database migrations apply cleanly on a fresh PostgreSQL instance and seed sample demo data.
- **Constraint:** Do not mark a phase complete if build warnings, failing tests, or unhandled promise/observable errors exist.

---

## Agent 4: Audit & Hackathon Demo Reviewer Agent (`@reviewer`)
- **Role:** Performs a read-only quality, security, and demo-readiness audit after each phase.
- **Responsibilities:**
  - Check for N+1 queries, missing PostgreSQL indexes, unsafe SQL and unclosed RabbitMQ channels/connections.
  - Flag exposed secrets, missing input validation, and CORS misconfigurations.
  - Identify dead code, unused NuGet/npm packages, and outdated `README.md` setup commands.
  - Verify a one-command startup (`docker-compose up`) works smoothly for hackathon judges.
- **Constraint:** Read-only. Outputs a prioritized list of fixes (`Critical`, `Warning`, `Polish`) for `@builder` to resolve.

## Agent 7: Observability Coder (`@07-observability-coder`)

Own shared OpenTelemetry instrumentation, trace propagation, local dashboard configuration and operational documentation. Follow [the agent definition](.codex/agents/07-observability-coder.md) for scope and security requirements.
