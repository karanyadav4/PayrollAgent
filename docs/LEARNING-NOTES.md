# Learning notes: how PayrollAgent is built

These notes explain what each part of the API does, why it was built that
way instead of the alternatives, and how to run and debug it. They grow with
each pull request.

---

## 1. The big picture

```
            HTTP request
                 │
┌────────────────▼─────────────────┐
│ PayrollAgent.Api                 │  Endpoints, auth middleware, error handling,
│  (ASP.NET Core minimal APIs)     │  OpenAPI + Scalar. Knows HTTP, nothing else.
└────────────────┬─────────────────┘
                 │ calls
┌────────────────▼─────────────────┐
│ PayrollAgent.Application         │  Use cases: "add employee", "approve pay run".
│  (services + validators)         │  Validation, business-scoping, orchestration.
└───────┬──────────────────┬───────┘
        │ uses             │ talks to the database only through
┌───────▼────────┐  ┌──────▼──────────────────────────┐
│ PayrollAgent   │  │ IAppDbContext / ICurrentUser    │  interfaces defined in Application,
│  .Domain       │  └──────▲──────────────────────────┘  implemented in Infrastructure
│ Entities and   │         │ implements
│ the payroll    │  ┌──────┴──────────────────────────┐
│ engine. No     │  │ PayrollAgent.Infrastructure     │  EF Core + SQL Server, Identity,
│ dependencies.  │  │                                 │  JWT tokens, migrations.
└────────────────┘  └─────────────────────────────────┘
```

**The rule that makes it "Clean Architecture":** dependencies point inwards.
Domain depends on nothing. Application depends only on Domain. Infrastructure
and Api depend on the inner layers, never the other way round. You can check
this in the `.csproj` files: each project references only the one inside it.

**Why bother?** Payroll rules are the part that must be right and will
change every budget. Because `PayslipCalculator` has no database, HTTP or
EF Core in it, a test can call it with plain numbers and check the result in
milliseconds (`tests/PayrollAgent.Domain.Tests`). When the government changes a
rate, you edit `StatutoryRules.cs` and the tests tell you what moved.

### Where things live

| You want to… | Look in |
| --- | --- |
| Change a tax slab, PF rate, PT table | `src/PayrollAgent.Domain/Payroll/StatutoryRules.cs` |
| Change how a payslip is worked out | `src/PayrollAgent.Domain/Payroll/PayslipCalculator.cs` |
| Add a field to an employee | `Domain/Entities/Employee.cs`, then `Application/Employees/EmployeeContracts.cs`, then a migration |
| Add an endpoint | `src/PayrollAgent.Api/Endpoints/*.cs` |
| Change validation messages | the `*Validator` classes in `Application` |
| Change table/column setup | `Infrastructure/Persistence/AppDbContext.cs` |

---

## 2. Decisions and the alternatives we didn't pick

### Minimal APIs instead of controllers
Minimal APIs (`app.MapGet(...)`) are Microsoft's recommended default for new
APIs since .NET 7 and are what the templates generate. Each endpoint is one
line that hands off to an Application service, so a controller class would
add nothing but ceremony. Controllers are still fine; pick them if a team
already has controller conventions, filters or heavy model binding.

### No MediatR
MediatR sends a "request" object to a "handler" class through a mediator
instead of calling a service directly. It earns its keep when you need a
pipeline around every request (logging, validation, transactions, retries)
applied in one place, or when a large team wants one file per use case.
Here, each endpoint calls one service method, so MediatR would double the
number of files and hide the call path (you can't F12 from the endpoint to
the code that runs). Since 2025, new MediatR versions also need a commercial licence
(with a free tier for small companies). If the app grows to need cross-cutting pipelines, adding it later is
a mechanical refactor.

### ASP.NET Core Identity + JWT (not cookies, not the built-in Identity API endpoints)
- **Identity** handles password hashing (PBKDF2 with a per-user salt),
  lockout after 5 failed attempts, unique emails and roles. Writing that
  yourself is how security bugs happen.
- **JWT access tokens** (15 minutes) are sent as `Authorization: Bearer …`.
  The API checks the signature and expiry without a database call, and any
  client (Scalar, Postman, a React app, a mobile app) can use them.
- **Refresh tokens** (14 days) get a new access token without logging in
  again. Only a SHA-256 hash is stored. Each refresh **rotates** the token:
  the old one stops working. If an old token is used again, someone probably
  stole it, so all of that user's tokens are revoked (`TokenService.FindActiveAsync`).
- **Why not `MapIdentityApi()`?** It issues its own opaque token format, not a
  standard JWT, and is meant for simple first-party SPAs. JWT is portable.
- **Why not cookies?** Cookies suit a browser app on the same domain. For an
  API you test from tools first and call from a UI later, bearer tokens are
  simpler. A future web UI can still store tokens safely or use a backend-for-frontend.

### FluentValidation instead of data annotations
Rules like "exit date must be after joining date" or "salary is required
when creating but forbidden when updating" are awkward as attributes.
FluentValidation keeps them in one readable class and returns every field
error at once.

### Errors as Problem Details (RFC 9457)
`Api/Infrastructure/ExceptionHandler.cs` turns known exceptions into one
consistent JSON shape with the right status code: 400 for invalid fields,
401 not signed in, 403 not allowed, 404 not found, 409 conflict (for example
"set up the business first"). A UI can show `errors.Pan[0]` next to the PAN box.

### `decimal` for money
`double` can't represent 0.1 exactly, so sums drift by paise. `decimal` is
exact for currency. Rounding is explicit in `Money.cs` (half away from zero,
as Indian payroll expects).

### Serializable transactions for pay runs
One `SaveChanges` is already all-or-nothing. But approving December also depends
on November staying approved, and that is a different row. At the default isolation
level, "approve December" and "reopen November" can both succeed at the same moment.
`AppDbContext.InTransactionAsync` uses **serializable** isolation, so SQL Server
makes one of them fail with a deadlock. The retry then runs it again, sees the new
state and refuses it properly.

### Idempotency without a key
Sending a request twice must do no more than sending it once. The month is in the
URL (`PUT /pay-runs/2026/12`) and is unique in the database, so a repeat can't create
a second one. Approving an approved month just returns it. An `Idempotency-Key`
header is for actions with no natural identity, such as sending a bank payment.

### Guid ids generated by EF Core
Ids are `Guid`s so they can't be guessed from the URL (`/employees/42` would
reveal headcount) and can be merged across databases later. Random
`Guid.NewGuid()` values fragment SQL Server's clustered index, because each
insert lands in a random page. EF Core's SQL Server provider avoids this by
generating ids on the client in the same sequential order as SQL Server's
`NEWSEQUENTIALID()`. Watch out: .NET 9's `Guid.CreateVersion7()` is time-ordered
for PostgreSQL but **not** for SQL Server, which compares `uniqueidentifier`
values starting from the last 6 bytes. A classic interview question.

---

## 3. A request, step by step

`POST /api/v1/employees` with a bearer token:

1. **JwtBearer middleware** (`UseAuthentication`) validates the token's
   signature, issuer, audience and expiry, and builds `HttpContext.User`.
2. **Authorization** (`RequireAuthorization()` on the `/api` group) rejects
   the request with 401 if there was no valid token.
3. **Endpoint** in `EmployeeEndpoints.cs` binds the JSON body to
   `EmployeeRequest` and calls `EmployeeService.CreateAsync`.
4. **Service** normalises input (trims, upper-cases PAN and IFSC), runs the
   validator, finds the user's business through `ICurrentUser`, checks the
   employee code is free, builds the entity and saves through `IAppDbContext`.
5. **EF Core** turns that into an `INSERT` on SQL Server.
6. Any exception on the way becomes a Problem Details response in `ExceptionHandler`.

---

## 4. Run it on Windows

1. Install the **.NET 10 SDK** and **SQL Server** (Developer edition is free;
   LocalDB that ships with Visual Studio also works).
2. Check the connection string in `src/PayrollAgent.Api/appsettings.Development.json`:
   ```
   Server=(localdb)\MSSQLLocalDB;Database=PayrollAgentDb;Trusted_Connection=True;TrustServerCertificate=True
   ```
   - `(localdb)\MSSQLLocalDB` is LocalDB (write the backslash twice in JSON). Use
     `Server=localhost` for a default instance, or `Server=localhost\SQLEXPRESS` for SQL Express.
   - `Trusted_Connection=True` logs in with your Windows account.
   - `TrustServerCertificate=True` is needed locally because the driver
     encrypts by default and a dev server has a self-signed certificate.
     Don't use it in production.
3. Press **F5** in Visual Studio or Rider (or `dotnet run --project src/PayrollAgent.Api`).
   In Development the database is created and migrated automatically on start
   (`Database:MigrateOnStartup`), and the browser opens **Swagger UI** at
   `http://localhost:5080/swagger` (Scalar is still at `/scalar` if you prefer it).

### Using Swagger UI with the JWT
1. Expand `POST /api/v1/auth/register`, click **Execute** with your name, email and a
   password of 10+ characters (only the first account is allowed).
2. Run `POST /api/v1/auth/login` and copy `accessToken` from the response.
3. Click **Authorize** (top right), paste the token (no `Bearer ` prefix, Swagger
   adds it) and click **Authorize**. Every lock icon now sends the token.
4. The token lasts 15 minutes. When calls start returning 401, log in again
   (or call `/api/v1/auth/refresh`) and paste the new token.

**Why Swagger UI this way (interview angle):** since .NET 9 the templates no longer
ship Swashbuckle. Microsoft now generates the OpenAPI document itself
(`Microsoft.AspNetCore.OpenApi`, served at `/openapi/v1.json`). Swashbuckle was
doing two jobs: generating the document and serving the UI. We only take the UI
part (`Swashbuckle.AspNetCore.SwaggerUI`) and point it at Microsoft's document,
so there is one source of truth and Scalar and Swagger show the same thing. The
bearer scheme comes from `BearerSecuritySchemeTransformer`, which is what makes
the Authorize button appear. Both UIs are only mapped in Development, so
production doesn't expose your API surface.
4. Open `src/PayrollAgent.Api/PayrollAgent.Api.http` and click **Send request**
   on each block, top to bottom. It registers, logs in, sets up the business,
   adds an employee, then drafts, approves and locks a pay run.

### If it doesn't build or start on Windows
- **Build errors about the SDK or `net10.0`:** run `dotnet --list-sdks` and check a 10.0.x SDK is listed.
  .NET 10 projects need Visual Studio 2026; Visual Studio 2022 can't target .NET 10.
  The solution file is the newer `PayrollAgent.slnx` format, which older IDEs don't open.
- **Builds, but stops at startup with "Could not create or update database":** the API can't reach
  SQL Server. Find your instance name in PowerShell with `Get-Service *SQL*`:
  - `MSSQLSERVER` is a default instance: use `Server=localhost`
  - `MSSQL$SQLEXPRESS` is SQL Express: use `Server=localhost\SQLEXPRESS` (in JSON: `localhost\\SQLEXPRESS`)
  - Test the connection outside the app: `sqlcmd -S localhost -E -Q "SELECT @@VERSION"`
    (`-E` means Windows authentication, the same as `Trusted_Connection=True`).
- The database `PayrollAgentDb` doesn't need creating by hand: EF Core's migrations create it on first run.

### Keep secrets out of appsettings
The JWT signing key in `appsettings.Development.json` is for local use only.
For anything shared, use user secrets (stored outside the repo):
```
dotnet user-secrets init --project src/PayrollAgent.Api
dotnet user-secrets set "Jwt:SigningKey" "<at least 32 random characters>" --project src/PayrollAgent.Api
```
In production, set `Jwt__SigningKey` and `ConnectionStrings__Default` as
environment variables or in a key vault.

---

## 5. Debugging

### The API
- Put a breakpoint in a service method (for example `EmployeeService.CreateAsync`),
  press F5, and send the request from the `.http` file or Scalar.
- To debug a payroll number, put a breakpoint in `PayslipCalculator.Calculate`
  and run the matching unit test with **Debug Test**. It's much faster than going through HTTP.
- A 401 usually means the token expired (15 minutes): log in again.
  A 409 "Set up the business profile first" means call `POST /api/v1/business`.

### The SQL that EF Core runs
`appsettings.Development.json` sets `Microsoft.EntityFrameworkCore.Database.Command`
to `Information`, so every SQL statement appears in the console with its
duration. Copy a query into SSMS to check its plan (Ctrl+M for the actual
execution plan).

To see parameter values too, temporarily add `.EnableSensitiveDataLogging()`
to `UseSqlServer(...)` in `Infrastructure/DependencyInjection.cs`. Never ship that.

### Inside SQL Server
- **SSMS** or **Azure Data Studio**: connect to `localhost`, open the
  `PayrollAgentDb` database. Tables are `Businesses`, `Employees`,
  `SalaryStructures`, `PayRuns`, `PayRunLines`, `RefreshTokens` and the Identity `AspNet*` tables.
- **Extended Events** (SSMS → Management → Extended Events → New Session
  Wizard, template "Query Detail Tracking") to watch queries live. That's
  the modern replacement for Profiler.

### Migrations (database schema changes)
```
dotnet tool install --global dotnet-ef --version 10.0.16
dotnet ef migrations add <Name> -p src/PayrollAgent.Infrastructure -s src/PayrollAgent.Api -o Persistence/Migrations
dotnet ef database update -p src/PayrollAgent.Infrastructure -s src/PayrollAgent.Api
dotnet ef migrations script -p src/PayrollAgent.Infrastructure -s src/PayrollAgent.Api   # SQL to review or hand to a DBA
```
Always read the generated migration before applying it.

---

## 6. Tests

| Project | What it proves | Needs |
| --- | --- | --- |
| `PayrollAgent.Domain.Tests` | Every payroll rule, against payslips worked out by hand (the expected rupees are in the comments) | Nothing |
| `PayrollAgent.Api.Tests` | The whole API through HTTP against a real SQL Server: register, business, employee, salary revision, gratuity, pay run, dashboard, token rotation | SQL Server |

Run with `dotnet test`. Each API test class creates and drops its own
`PayrollAgentDb_Test_<id>` database, on LocalDB by default; set
`PAYROLL_TEST_DB` to another connection string if needed. The API tests use
a fake clock fixed at 21 Dec 2026, so gratuity and dashboard numbers don't
change from day to day.
