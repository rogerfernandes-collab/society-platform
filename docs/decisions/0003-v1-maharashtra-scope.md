# 0003 — V1 jurisdiction and reporting scope: Maharashtra

- **Status:** Accepted
- **Date:** 2026-12-04
- **Owners / reviewers:** Product owner

## Context

The product is a SaaS for trusts/societies, and the initial report catalogue is based on the Maharashtra Charity Commissioner public-trust accounts and audit schedules.

## Decision

V1 targets Trust and Society tenant profiles in Maharashtra. V1 does not verify legal or statutory eligibility, determine the applicable public-trust path, or block onboarding based on that determination. Other state jurisdictions and separate cooperative-registry reporting frameworks remain outside the initial product focus unless added through a later scope decision.

## Consequences

- V1 onboarding and reports are Maharashtra-focused.
- The application stores user-entered registration information as profile data; it must not present that information as verified eligibility or statutory approval.
- The product will represent the broad entity category and the entity's legal registrations separately. Both use controlled master/reference tables; adding an entity category does not itself make it eligible for a statutory reporting path.
- A religious/charitable society registered under the Societies Registration Act, 1860 can fall within the Maharashtra public-trust path after the required inquiry/registration process. V1 does not evaluate whether a particular tenant qualifies.
- Statutory forms and eligibility checks are outside V1. Future statutory reporting must be reviewed against current rules and client-specific evidence before activation.
- Keep jurisdiction and report-template/rule versions in configuration so later states or entity classes can be added without rewriting the core ledger.

## References

- [Product vision](../product/vision.md)
- [Scope and boundaries](../product/scope.md)
- [Statutory reports and exports](../product/reports-exports.md)
- [Build readiness and open business decisions](../product/build-readiness.md)
- [Maharashtra Charity Commissioner FAQ](https://charity.maharashtra.gov.in/en-us/faq)
- [Maharashtra Public Trusts Act](https://charity.maharashtra.gov.in/Portals/0/Files/MPTAct1950.pdf)
