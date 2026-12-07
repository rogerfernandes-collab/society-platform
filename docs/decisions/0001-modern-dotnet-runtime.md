# 0001 — Modern .NET runtime

- **Status:** Accepted
- **Date:** 2026-11-27
- **Owners / reviewers:** Product owner; confirm hosting compatibility during implementation planning.

## Context

The initial technology notes proposed .NET 8. The user agreed to move to the latest .NET version. The backend is a cloud API and worker, so the modern cross-platform .NET platform is the relevant product; the older Windows-only product named .NET Framework is not the target.

## Options considered

- .NET 11: latest release as of 2026-11-27; Standard Term Support.
- .NET 10: current Long Term Support release.

## Decision

Set modern .NET / ASP.NET Core 11 as the target runtime, subject to verifying Azure hosting and dependency compatibility before implementation. As of this decision, Microsoft lists support through 2028-11-14. Establish a runtime upgrade policy before production.

## Consequences

- Do not target .NET Framework 4.x for the cloud API.
- Recheck the supported runtime and hosting matrix when implementation begins and before production deployment.
- .NET 10 is the LTS fallback if the project prioritizes the LTS servicing channel over the newest release.

## References

- [Microsoft .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy)
- [Architecture overview](../architecture/overview.md)
- [Product requirements](../product/requirements.md)
