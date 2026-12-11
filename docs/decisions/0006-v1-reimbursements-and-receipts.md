# 0006 — V1 reimbursement and receipt scope

- **Status:** Accepted
- **Date:** 2026-12-05
- **Owners / reviewers:** Product owner

## Context

Transaction capture needs consistent handling for reimbursements and receipts.

## Decision

- Reimbursements are a V1 expense category posted to a separate reimbursement expense account.
- Under the V1 cash-basis policy, recognize reimbursement expense when the claim is paid.
- The application does not issue or number receipts in V1. A tenant may attach a receipt issued outside the application as supporting evidence.
- A future receipt number is proposed as YYYYMMDD followed by a sequential number. The text specified six sequence digits while the example contains seven placeholders; sequence width remains unresolved and must be confirmed before implementing receipt issuance.

## Consequences and remaining details

- Optional fields may include claimant, claim/reference, purchase date, purpose, payment date/account, original receipt(s), and reimbursement payment evidence. They are not required to post in V1.
- Avoid double-counting: the reimbursement should not also be recorded as a separate expense transaction for the same purchase.
- Refine reimbursement fields and any claim-approval workflow in a later phase if the pilot requires them.
- Receipt series rules, reset behavior, printed template, cancellation/reissue behavior, and sequence width are later-phase requirements.

## References

- [V1 accounting and transaction scope](0005-v1-accounting-and-transactions.md)
- [Transaction capture design](../domain/transaction-capture.md)
- [Requirements](../product/requirements.md)
- [Build readiness](../product/build-readiness.md)
