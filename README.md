# Fertilizer Retail Shop ERP

ASP.NET Core 8 MVC, EF Core 8, SQL Server, Bootstrap 5.

## Read this first: what has and has not been verified

The build machine could not reach nuget.org and had no SQL Server. So:

| Checked | How |
|---|---|
| Business rules (34 tests, `tests/FertErp.Tests`) | Run for real. No packages needed. |
| Services and posting flows | Run against a temporary in-memory **stand-in** for EF Core (not shipped) |
| Screens | Headless Chrome walkthrough on the same stand-in: sign-in with two-step, import, purchase, keyboard billing, hold and resume, credit memo, returns, receipts, approvals, day close, 104 pages, role refusals |
| Stored data against `001`/`002` SQL | Flow data checked for column lengths, decimal scale, foreign keys, unique indexes and value rules |
| SQL scripts `001`, `002`, `004` | Parsed with sqlfluff (T-SQL). **Never executed.** |
| `003_backup.sql` | Read through only. The parser does not support `BACKUP`. **Never executed.** |

**Not verified:** compiling against the real EF Core SQL Server package, translation of queries to SQL, the SQL scripts on a server, the triggers, the raw SQL in `DbPrimitives.cs`, real concurrency, speed, and backup/restore.

Treat the code as **not ready for live use** until steps 1 and 2 below pass on your machine. The stand-in is not EF Core, so build or run-time errors are possible.

## 1. Build and test

Needs the .NET 8 SDK and SQL Server 2019 or later (database compatibility level 130 or higher).

```powershell
dotnet build FertErp.sln
dotnet run --project tests/FertErp.Tests
```

## 2. Run the acceptance tests on SQL Server

Use a **new, empty, throw-away** database. The tests stop if it already has users.

```powershell
sqlcmd -S localhost -E -C -Q "CREATE DATABASE FertErpTest"
sqlcmd -S localhost -E -C -b -I -d FertErpTest -i database/001_schema.sql
sqlcmd -S localhost -E -C -b -I -d FertErpTest -i database/002_constraints.sql
sqlcmd -S localhost -E -C -b -I -d FertErpTest -i database/005_trusted_devices.sql
$env:FERTERP_TEST_DB = "Server=localhost;Database=FertErpTest;Trusted_Connection=True;TrustServerCertificate=True"
dotnet run --project tests/FertErp.SqlTests
```

There are 45 tests. They include two parallel sales of the last bags, the same request sent twice at once, and attempts to edit posted records. Drop and recreate the database before each run.

On the stand-in, the two parallel-sale tests ran one request after the other, and the trigger test did not run.

## 3. Set up the application

```powershell
sqlcmd -S localhost -E -C -Q "CREATE DATABASE FertErp"
sqlcmd -S localhost -E -C -b -I -d FertErp -i database/001_schema.sql
sqlcmd -S localhost -E -C -b -I -d FertErp -i database/002_constraints.sql
sqlcmd -S localhost -E -C -b -I -d FertErp -i database/005_trusted_devices.sql
dotnet dev-certs https --trust
$env:Seed__OwnerPassword = "<at least 10 characters, letters and numbers>"   # first run only
dotnet run --project src/FertErp.Web
```

Open https://localhost:7180 and sign in as `owner`. You must change the password, then set up two-step sign-in with an authenticator app. The connection string for this local run is in `appsettings.Development.json`.

**Trusted PCs.** Once a user has two-step sign-in on, they can tick "Remember this PC" at sign-in. That browser is then trusted and later signs in with only the authenticator code — the password is skipped (binds to that browser, by a cookie; only a hash of the token is stored). Trusted browsers are dropped automatically when the user's password or two-step secret changes, by the admin's **Forget trusted PCs** option on the user, or by "Use a different account" on the sign-in page. Do not tick it on a shared or public PC. Turn the feature off for the whole site with `Security:AllowTrustedDevice = false`; set the trust length with `Security:TrustedDeviceDays` (default 30).

Before the first real bill:

1. Company and shop details. Set the shop code (up to 3 characters) **before** billing, because it starts every document number.
2. Licences with scans. Billing for a category is blocked without a valid licence.
3. Products, unit conversions, GST rates and prices. **Check every HSN code and rate with your CA.**
4. **Purchase limits. None are pre-loaded.** Until you add them, no limit is enforced.
5. Booking validity (seeded as 48 hours). Confirm the current rule.
6. Users, shops and role permissions.
7. Opening stock and balances: Admin > Excel import. Use "Check only" first. `UnitCost` excludes GST.

## 4. Production

- Publish with `dotnet publish src/FertErp.Web -c Release`. Serve over HTTPS only, with a trusted certificate. Put the connection string in an environment variable (`ConnectionStrings__FertErp`), and set `AllowedHosts` to your host name.
- Run the app with the limited login in `004_app_login.sql`, so it cannot alter tables or disable triggers.
- Back up `App_Data/keys` and `App_Data/uploads` along with the database. **If the keys are lost, two-step sign-in secrets cannot be read.** Restrict access to the keys folder; set up key encryption on a shared server.
- Backups: adapt and schedule `003_backup.sql`, copy files off-site, and **test a restore** against the targets (15 minutes data loss, 4 hours to restore).
- Logs go to the console or the host only. Add a file or central log sink.
- If the owner loses the authenticator and there is no second owner, a database administrator can run:
  `UPDATE dbo.Users SET TotpEnabled = 0, TotpSecretProtected = NULL WHERE UserName = 'owner';`
  Consider creating a second owner account instead.

## Project layout

| Folder | Content |
|---|---|
| `src/FertErp.Domain` | Entities and enums |
| `src/FertErp.Application` | Rules: tax, units, FEFO, licences, limits, credit, journals, TOTP, Excel |
| `src/FertErp.Infrastructure` | EF Core context, posting services, reports, import |
| `src/FertErp.Web` | MVC screens, `/api/lookup`, security |
| `database` | Schema, constraints and triggers, trusted devices, backup, app login |
| `docs/TRACEABILITY.md` | Status of every requirement |

The database is created from the SQL scripts; there are no EF migrations. A change to an entity needs a matching script.

## Billing keys

`F2` product or barcode, `F4` farmer, `Enter` pick the first match, `F8` hold, `F9` post.

## Assumptions made on the open questions

| Question | Assumption |
|---|---|
| Shops and counters | Several shops, several counters |
| Retail or wholesale | **Retail only.** No separate wholesale accounts (C-06) |
| Categories | Fertilizer, seed, pesticide, micronutrient, bio-input, tools |
| Offline billing | Not included |
| PoS export | An `.xlsx` with columns `Reference` and `Quantity` (bags). Adapt this to your real export. |
| GST registration | Regular (not composition), sales to farmers (B2C), selling prices include GST |
| Interest on credit | None |
| Inspector's formats | Unknown. The print layouts are working drafts. |
| Credit due date | Kharif: December. Rabi: May. Can be changed on each bill. |

## Confirm before go-live

- **CA:** HSN codes and rates; GSTR-1 and GSTR-3B working data; posting accounts. When total GST is an odd number of paise, CGST and SGST differ by one paisa; confirm this is acceptable.
- **District agriculture officer:** purchase limits and booking rules; cash and credit memo (Form M); stock books (Form N); pesticide registers and returns; seed Form D. Check the current FCO amendments.
- **A Telugu reader:** the Telugu labels on the printed memo.
