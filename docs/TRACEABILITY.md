# Requirement traceability

**Built** = code written. It was exercised only as described in the README: nothing has run on real EF Core or SQL Server yet.
**Part** = some of it is missing. **No** = not built. M, S and C are the priorities in the requirements.

## Before go-live: Must items that are not complete

- **FR-21:** statutory memo layout and Telugu text are not verified. Print layouts are fixed Razor pages.
- **C-05 to C-08:** registers and returns are working data, not confirmed statutory formats.
- **C-06:** no wholesale accounts. If the shop sells wholesale, this must be built.

## Functional requirements

| ID | P | Status | Notes |
|---|---|---|---|
| FR-01 | M | Built | Series are created per shop, document type and financial year |
| FR-02 | M | Built | Scans; 90/60/30-day alerts, checked every 6 hours and on demand |
| FR-03 | M | Built | GST rate is a separate effective-dated screen |
| FR-04 | M | Built | A loose quantity that cannot be stored exactly in 3 decimals is refused |
| FR-05 | M | Built | MRP, notified maximum, selling and purchase rates |
| FR-06 | M | Built | Aadhaar-shaped numbers are refused |
| FR-07 | M | Built | |
| FR-08 | S | No | Purchase orders and partial receipts |
| FR-09 | M | Built | |
| FR-10 | M | Built | Charges are spread by line value |
| FR-11 | S | No | Three-way match |
| FR-12 | M | Built | Returns, debit notes, scheme claims and settlement |
| FR-13 | M | Built | Append-only ledger |
| FR-14 | M | Built | Batches listed first-expiry first; alerts at 90 days; quarantine is a button. Expired stock cannot be billed even before it is moved. |
| FR-15 | S | No | Godown transfers |
| FR-16 | M | Built | With approval |
| FR-17 | S | Part | Reorder level and low/slow report. No season-wise demand view. |
| FR-18 | M | Built | A hold blocks the batch in all shops |
| FR-19 | M | Built | |
| FR-20 | M | Built | |
| FR-21 | M | Part | A4, A5, thermal; bilingual memo. **Verify layout and Telugu.** |
| FR-22 | M | Built | One PoS reference is one header for the bill; file reconciliation |
| FR-23 | M | Built | |
| FR-24 | C | No | Quotations and advance bookings |
| FR-25 | M | Built | |
| FR-26 | M | Built | |
| FR-27 | M | Built | |
| FR-28 | S | No | Interest |
| FR-29 | S | Part | Consent is recorded. No SMS or WhatsApp sending. |
| FR-30 | M | Built | Bank statement matching (Accountant role) is not built |
| FR-31 | S | Part | Double entry, trial balance, profit and loss. **No balance sheet.** |
| FR-32 | M | Built | |
| FR-33 | M | Built | Working data for B2C retail. No GST portal file. |
| FR-34 | S | Part | Excel. **No Tally export.** |
| FR-35 | M | Built | |
| FR-36 | M | Built | |
| FR-37 | M | Built | See the "User activity" report |
| FR-38 | M | Built | Suppliers, farmers, products, opening stock and balances. All or nothing. |
| FR-39 | C | No | Only the lookup API used by billing |

## Business rules

| ID | Status | Where |
|---|---|---|
| BR-01 | Built | Conditional stock update and a database `CHECK` |
| BR-02 | Built | `BatchRules`; no override for any role |
| BR-03 | Built | `LicenceRules`; renewal pending needs uploaded proof |
| BR-04 | Built | Service check and database `CHECK` |
| BR-05 | Built | Separate lines; there is no bundling feature |
| BR-06 | Built | Cancellation and notes; database triggers (not yet run) |
| BR-07 | Built | Number taken inside the posting transaction; unique index |
| BR-08 | Built | Self-approval only for an owner who is the shop's only active user, with an audit entry. The refusal is tested; the single-user exception is not. |
| BR-09 | Built | |
| BR-10 | Built | Effective-dated GST rates, purchase limits and booking validity |

## Compliance

| ID | Status | Notes |
|---|---|---|
| C-01 | Built | |
| C-02 | Built | Manual reference; no government API |
| C-03 | Built | Configurable. **No limits pre-loaded.** |
| C-04 | Built | Booking ID, passbook, expiry |
| C-05 | Part | Price ceiling and daily stock/price list built. Form M layout to verify. |
| C-06 | Part | Stock register working data. Retail only. Form N to verify. |
| C-07 | Part | Memo, daily stock and price, stock and sale registers. Return formats to verify. |
| C-08 | Part | Lot, source, daily display, Form D working data. Format to verify. |
| C-09 | Built | Rates to verify per product |

## Reports

44 reports with filters, Excel download and PDF through the browser's print dialog, plus an inspection pack.
**Missing:** pending purchase orders (needs FR-08) and transfers (needs FR-15).

## Roles

Permissions are per screen and action, limited to assigned shops, and checked on the server. Storekeeper transfers and Accountant bank matching are not available because the features are not built.

## Non-functional requirements

| Area | Status |
|---|---|
| Performance targets | **Not tested** |
| Backup targets | Script only, **not tested** |
| Security | HTTPS, hashed passwords, owner two-step (TOTP), lockout, session timeout, server checks, anti-forgery, content security policy. No outside security review. |
| Privacy | Mobile masking, consent record, export permission |
| Usability | Keyboard billing. **Screens are in English only**; Telugu is on the printed memo and in product names. |
| Hardware | Keyboard-type barcode scanner; browser printing. Not tried on real printers or scanners. |
| Maintainability | Rules are configurable. **Print templates are not configurable.** No file logging. Rule tests and SQL acceptance tests included. |

## Acceptance criteria

| Criterion | Evidence so far |
|---|---|
| Last bag sold once | Sequential only. **Run the SQL tests.** |
| Expired and stop-sale batches blocked for all roles | Passed on the stand-in (as owner) |
| Repeated submit or PoS reference | Passed on the stand-in |
| Return restores batch, tax, balance; unsaleable to quarantine | Passed on the stand-in |
| Lapsed licence blocks category | Passed on the stand-in |
| Stock reports match ledger | Balances equal ledger on the stand-in |
| Sales tax matches GST report | Register, HSN summary, GSTR-3B and ledger agree on the stand-in |
| Backup restore meets targets | **Not tested** |
