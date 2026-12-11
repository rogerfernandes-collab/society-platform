# 0009 — SignalR for queued-work status

- **Status:** Accepted
- **Date:** 2026-12-08
- **Owners / reviewers:** Product owner

## Context

Users need timely status for asynchronous imports and, later, document extraction and report jobs. Raw WebSockets would require the application to implement connection management, transport fallback, and message routing itself.

## Decision

Use ASP.NET Core SignalR for server-to-client status notifications. SignalR uses WebSockets when available and provides fallback transports. RabbitMQ remains the work queue; SignalR is only the user notification channel. Persist job/batch state in the database before sending a notification. The UI then fetches current state from the authorized API. Poll the status endpoint when disconnected and refresh after reconnect.

For import processing, the worker writes progress/status and a status-event outbox record. A queue status consumer in the API publishes the event through the authenticated SignalR hub. Hub connections join server-assigned groups only after Control Plane membership/access authorization. Do not trust client-supplied tenant IDs or group names. Notify only authorized users; messages contain minimal resource IDs/status/counts, not document contents or financial line data. Every status fetch is reauthorized against the tenant and resource.

## Consequences

- Angular receives near-real-time status without custom raw WebSocket protocol/connection management.
- Database state is durable and authoritative; missed/disconnected events are recovered by fetching/polling.
- Hub group membership must be recomputed after reconnect and revoked when access is disabled.
- If the API is scaled to multiple instances, use Azure SignalR Service or another supported scale-out backplane; select based on hosting and expected connection volume.

## References

- [Architecture overview](overview.md)
- [Technical architecture diagrams](technical-architecture-diagrams.md)
- [Requirements](../product/requirements.md) (REQ-068)
- [Microsoft: ASP.NET Core SignalR overview](https://learn.microsoft.com/en-us/aspnet/core/signalr)
- [Microsoft: SignalR users and groups](https://learn.microsoft.com/en-us/aspnet/core/signalr/groups)
