# Kamntra — Backend update record

ASP.NET Core API, branch `K&D_Store`. Newest first. Add a new entry on top for each update.
The React app has its own `Kamntra.md` in the frontend repository.

## 2026-12-27

### Not committed yet (described from the code, not tested)
- Business partner codes: a customer, vendor or lead saved without a code gets the next
  one (C00001, V00001, L00001). This also applies to data import.
- Document numbers are reserved in one database step, so two saves cannot get the same one.
- An A/R invoice with a credit note against it cannot be cancelled until the credit note is.
- Cancelling a credit note reopens its invoice when no other credit note remains.

## 2026-12-25

- `4cbf5d1` Replaced the initial database migration. A database created with the old one
  cannot be upgraded and has to be recreated.

## 2026-12-21

- `fd27bdf` Fixed missing or wrong stock and cost postings: moving average across
  warehouses, cost of goods sold, returns and credit memos, Goods Receipt / Goods Issue
  journal entries, Stock Transfer, service items and locked periods.

## 2026-12-20

- `a036ca3` A company cannot be deleted once any transaction exists. Fixed missing document
  number ranges. Data export hides sensitive fields. Connection string handling updated.
- `954c817` Read-only Journal Voucher report endpoints.

## Still open

- There is no `ModelSnapshot.cs`, so the next `dotnet ef migrations add` would likely
  recreate every table.
- The branch `claude/usd-books` (books kept in USD) is not merged.
