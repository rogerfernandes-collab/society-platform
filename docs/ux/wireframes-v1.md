# V1 low-fidelity screen map

**Status:** Draft interaction blueprint; review before visual design or implementation. The layouts are intentionally low fidelity and use the current two-level access model.

## Application shells

| Shell | Primary users | Navigation |
|---|---|---|
| Product Admin | Product-company administrator | Tenants, Create Tenant, Tenant Access |
| Tenant workspace | Read-only, Write, Tenant Admin | Home, Accounting, Reports, Tenant Profile |

Product Admin and tenant workspaces use separate routes and authorization. Product Admin can provision tenants but cannot open tenant accounting records or documents.

## 1. Product Admin: tenant directory

```text
┌───────────────────────────────────────────────────────────────┐
│ Product Admin                                      [Profile]  │
├───────────────────────────────────────────────────────────────┤
│ Tenants                                         [+ New Tenant] │
│ [Search name / tenant ID] [Status filter]                     │
│                                                               │
│ Tenant name        Type       Created       Status     Open   │
│ Example Trust      Trust      07 Dec 2026   Active     [View] │
│ Example Society    Society    07 Dec 2026   Active     [View] │
└───────────────────────────────────────────────────────────────┘
```

**Create Tenant** collects tenant name, Trust/Society type, and initial Tenant Admin email. The directory shows only tenant name, type, and lifecycle status. The Tenant Admin completes the authoritative organization and registration profile after accepting access; V1 performs no eligibility verification.

## 2. Tenant Home: setup and next action

```text
┌───────────────────────────────────────────────────────────────┐
│ Example Trust                          FY 2026-27 [Tenant ▼]  │
├───────────────┬───────────────────────────────────────────────┤
│ Home          │ Accounting setup                              │
│ Accounting    │ FY: [1 Apr 2026 - 31 Mar 2027]                 │
│ Reports       │ Precision: [2 decimals ▼]                     │
│ Tenant Profile│ Commenced this FY? [Yes / No]                 │
│               │ Opening balances: [Not started / Complete]     │
│               │ Chart of accounts: [Needs setup / Complete]    │
│               │                                               │
│               │ [Continue setup]                              │
│               │                                               │
│               │ Recent transactions / FY totals after setup   │
└───────────────┴───────────────────────────────────────────────┘
```

Before opening balances are complete, the home page explains why transaction entry is unavailable and links to manual entry/import of opening balances. Do not imply that “commenced this FY” automatically means all opening balances are zero.

## 3. Accounting: transaction list

```text
┌───────────────────────────────────────────────────────────────┐
│ Accounting                               [+ New Transaction]  │
│ [From date] [To date] [Income/Expense/Transfer] [Account ▼]  │
├───────────────────────────────────────────────────────────────┤
│ Date       Type      Description      Amount      Accounts    │
│ 05 Dec     Expense   Water bill       ₹2,350.00   Bank + 1    │
│ 03 Dec     Income    Donation         ₹5,000.00   Cash + 1    │
│ 01 Dec     Transfer  Bank transfer   ₹10,000.00   Bank A → B  │
└───────────────────────────────────────────────────────────────┘
```

Read-only users see the list and transaction details. Write users see the create action. A document link is shown only to its uploader or Tenant Admin; other tenant users do not see a link or filename.

## 4. Accounting: new transaction

```text
┌───────────────────────────────────────────────────────────────┐
│ New Transaction                                               │
│ Date [dd/mm/yyyy]  Type [Income ▼]  Amount [₹ 0.00]          │
│ Description [Free text____________________________________]  │
│                                                               │
│ Through account (cash/bank) [Select account ▼]                │
│ Account allocation                                            │
│ Account [Select income account ▼]       Amount [₹ 0.00]       │
│ Account [Select income account ▼]       Amount [₹ 0.00]       │
│ [+ Add allocation]                         Allocated ₹ 0.00   │
│                                                               │
│ Accounting preview                                            │
│ Debit account / amount                Credit account / amount │
│ Cash/Bank        ₹ 0.00               Income account 1 ₹ 0.00 │
│                                      Income account 2 ₹ 0.00  │
│ Difference: ₹ 0.00  [Balanced]                                │
│ Evidence [Attach file] (optional)                              │
│                                      [Cancel] [Confirm & Post] │
└───────────────────────────────────────────────────────────────┘
```

For an expense, the allocated expense accounts are debited and the chosen cash/bank account is credited. A transfer asks for source and destination accounts and creates no income/expense line. The user cannot confirm while the allocation differs from the transaction total or the generated journal is unbalanced. Amount input and display follow the tenant's 2- or 4-decimal setting.

## 5. Reports: choose and preview

```text
┌───────────────────────────────────────────────────────────────┐
│ Reports                                                       │
│ [Income & Expense] [Balance Sheet]                            │
│ Current year [FY ▼] Previous year [Imported / Not applicable] │
│ As at / period [Dates]                 [Generate Preview]      │
├───────────────────────────────────────────────────────────────┤
│ Report title and tenant name                                  │
│ Current Year | Previous Year                                  │
│ Income / expense rows or Assets / Liabilities and Funds       │
│ Totals, surplus/deficit, and balance validation               │
│ Data source / imported-history note                            │
│                                                               │
│ Trustee 1 | Trustee 2 | Trustee 3 | Chartered Accountant      │
│ CA Membership No. __________________  UDIN __________________ │
│ [Export PDF] [Export Excel]                                   │
└───────────────────────────────────────────────────────────────┘
```

The prior-year state must be explicit: imported history, unavailable, or Not Applicable for a tenant marked as commenced in the selected current FY. Never replace missing values with zero without the user choosing that interpretation.

## Design review checklist

- Confirm the information hierarchy and whether Accounting and Reports appear in one tenant navigation rail.
- Confirm detailed core profile and registration fields. Tenant Admin user administration and signatory management are in scope; governance-profile fields are sequenced after core tenant setup.
- Confirm the account-allocation interaction and whether common accounts are suggested by transaction type.
- Review report rows, balance sign, surplus treatment, and sign-off labels with the pilot accountant.
- Validate the layouts at laptop and tablet widths and for keyboard/screen-reader use before high-fidelity styling.
