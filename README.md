# KAMNTTRA ERP (API)

The ASP.NET Core (.NET 10) API behind the KAMNTTRA web app, the POS till, the online shop and the
Stockroom inventory app. It listens on http://localhost:5182 in development.

## Running it

1. Give it a database. `DB_CONNECTION` (environment variable, used by hosted deploys) wins; otherwise it reads
   `ConnectionStrings:DefaultConnection`, which in development lives in user-secrets:

   ```bash
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=YOUR_DB;Username=YOUR_USER;Password=YOUR_PASSWORD"
   ```

   There is no built-in connection string: without one the API stops at startup and says what to set.
2. Give it a token signing key: user-secrets `Jwt:Key` in development, or the `Jwt__Key` environment variable.
3. `dotnet run`. Migrations are applied at startup.

## Keeping dead code out

Unused code was removed on 8 Dec 2026:

- 7 classes nothing used: `PaginationRequest`, `AddressFields`, `ResolveRequest`, `ResolvedItem`,
  `RunReportRequest`, `OpenInvoiceResponse` (incoming payments), `OpenAPInvoiceResponse` (outgoing payments)
  and `CandidateOptions`; the enums `EStatus` (`Core/Status.cs`) and Goods Receipt's `DocStatus`
  (`GoodsRecipt/enum.cs`).
- `AddMiddleWare` (`Core/Injection.cs`), which `Program.cs` never called, and the error handler only it used
  (`Core/Error.cs`). `Program.cs` sets up its own middleware.
- Constructor dependencies that were stored but never read: `MyDbContext` in the Electronic Documents,
  Electronic File Manager and Reference Field Links controllers, and `IWebHostEnvironment` in the A/R Invoice
  controller.
- An unused variable in `Glaccountdetermination/Overrides.cs` and unneeded `using` lines in about 165 files. Five files that held other uncommitted work at the time
(`MyDbContext.cs`, `Program.cs`, the User and Company controllers, the data import service) still have a few;
the check below lists them.

Left on purpose: Stock Revaluation's list accepts seven filters (`filteredBy`, `filter`, `admissionFrom/To`,
`expiryFrom/To`, `displayIssued`) that it ignores; they are part of its API, so they stay until the filters are
built or the screen stops sending them.

To check again (uses the rules in `.editorconfig`; exits non-zero and lists the lines when it finds any):

```bash
dotnet format style Kamnttra.csproj --diagnostics IDE0005 IDE0051 IDE0052 --severity info --verify-no-changes
```

To remove what it finds, run the same command without `--verify-no-changes`. These checks don't find
whole classes or public methods that nothing calls; search for the name before adding one, and before
removing one, as controllers, AutoMapper profiles, EF configurations and `*Service` / `*Repository`
classes are found by reflection.
