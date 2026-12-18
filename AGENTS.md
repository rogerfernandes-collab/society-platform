# AGENTS.md — Project Rules & Agent Roles

## Tech Stack & Architecture
- **Frontend:** Angular (TypeScript, Standalone Components, RxJS/Signals)
- **Backend:** .NET Web API (C#, Clean Architecture / Layered Services)
- **Database:** PostgreSQL (EF Core + Npgsql, snake_case migrations)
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
  - Design PostgreSQL schema changes and EF Core migration steps.
  - Define RabbitMQ exchanges, routing keys, message payloads, and retry/DLQ policies.
  - Map Angular components, services, and state flow.
- **Constraint:** Read-only. Outputs a Markdown plan with file paths and acceptance criteria; writes zero application code.

---

## Agent 2: Full-Stack Builder Agent (`@builder`)
- **Role:** Implements features strictly following `@planner`'s approved checklist.
- **Responsibilities:**
  - **.NET & PostgreSQL:** Write controllers/endpoints, service logic, EF Core entities, and run `dotnet ef migrations add`. Ensure async/await and cancellation tokens are used everywhere.
  - **RabbitMQ:** Implement idempotent publishers and consumers with explicit ack/nack handling and dead-letter routing.
  - **Angular:** Build typed API services, reactive forms, loading/error states, and modular UI components.
- **Constraint:** Must match existing folder conventions and reuse shared DTOs/models rather than duplicating types.

---

## Agent 3: Verification & Integration Tester Agent (`@tester`)
- **Role:** Proves each phase works end-to-end before moving to the next phase.
- **Responsibilities:**
  - Write and run .NET unit/integration tests (`dotnet test`), including RabbitMQ consumer message handling and EF Core repository tests.
  - Write and run Angular unit tests (`ng test` / Jasmine / Jest) and verify production build (`ng build`).
  - Verify database migrations apply cleanly on a fresh PostgreSQL instance and seed sample demo data.
- **Constraint:** Do not mark a phase complete if build warnings, failing tests, or unhandled promise/observable errors exist.

---

## Agent 4: Audit & Hackathon Demo Reviewer Agent (`@reviewer`)
- **Role:** Performs a read-only quality, security, and demo-readiness audit after each phase.
- **Responsibilities:**
  - Check for N+1 EF Core queries, missing PostgreSQL indexes, and unclosed RabbitMQ channels/connections.
  - Flag exposed secrets, missing input validation, and CORS misconfigurations.
  - Identify dead code, unused NuGet/npm packages, and outdated `README.md` setup commands.
  - Verify a one-command startup (`docker-compose up`) works smoothly for hackathon judges.
- **Constraint:** Read-only. Outputs a prioritized list of fixes (`Critical`, `Warning`, `Polish`) for `@builder` to resolve.
