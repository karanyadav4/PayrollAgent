# PayrollAgent learning guide: MediatR and SQL Server

Dec 21, 2026 · karan yadav

> Snapshot of the shared learning guide doc. The doc is the living copy; this file is refreshed when the guide changes.

## How to read this guide

This guide explains the PayrollAgent API’s choices at the depth a senior .NET interview asks for: why it does not use MediatR, and how it uses SQL Server through EF Core (connections, indexing, execution plans, locking, debugging). Each part gives the reasoning first, then the steps, so you can defend the choice in a code review rather than just follow it.

The stack it assumes:

- .NET 10 ASP.NET Core Web API, lean Clean Architecture: `PayrollAgent.Domain`, `PayrollAgent.Application`, `PayrollAgent.Infrastructure`, `PayrollAgent.Api`, plus xUnit test projects.
- ASP.NET Core Identity with JWT bearer tokens.
- EF Core with the SQL Server provider (Microsoft.EntityFrameworkCore.SqlServer). PostgreSQL was considered and parked; its notes are in the appendix.
- No MediatR. Controllers or minimal API endpoints call Application services directly.

The API is still being built on the `cc/dotnet-api` branch, which was not on GitHub when this was written. Code samples use the names that branch is planned to use (for example `PayrollDbContext`, `Employee`, `PayRun`). If a name differs once the code lands, the idea still holds; the next revision of this guide will match the real code.

Each section ends with the interview questions the topic tends to draw and a strong answer you can give, tied to this app.

## MediatR: why PayrollAgent skips it

PayrollAgent skips MediatR because, for one small team and roughly 20 to 40 use cases, it adds a layer of indirection and a licence question while solving a problem the app does not have. Controllers call Application services through plain interfaces, and cross-cutting concerns live in ASP.NET Core’s own pipeline.

### What MediatR actually does

MediatR is an in-process mediator. Instead of a controller calling `IPayRunService.RunAsync(...)`, it calls `_mediator.Send(new RunPayrollCommand(...))`, and MediatR finds the one class that implements `IRequestHandler<RunPayrollCommand, PayRunResult>` and calls it. Pipeline behaviours (`IPipelineBehavior<,>`) wrap every handler, which is where people put validation, logging, transactions and caching.

The value it gives:

- **Decoupling the caller from the handler.** The controller depends only on `IMediator`, not on each service.
- **One place for cross-cutting behaviour.** A `ValidationBehavior` runs FluentValidation before every command without each handler calling it.
- **A shape that matches CQRS.** One class per command or query keeps each use case small and easy to find.

### The same endpoint, both ways

Without MediatR (what PayrollAgent does):

```csharp
// Application layer
public interface IPayRunService
{
    Task<PayRunResult> RunAsync(Guid companyId, int year, int month, CancellationToken ct);
}

// Api layer
[HttpPost("payruns")]
public async Task<IActionResult> Run(RunPayrollRequest req, IPayRunService payRuns, CancellationToken ct)
    => Ok(await payRuns.RunAsync(req.CompanyId, req.Year, req.Month, ct));
```

With MediatR:

```csharp
public record RunPayrollCommand(Guid CompanyId, int Year, int Month) : IRequest<PayRunResult>;

public class RunPayrollHandler(PayrollDbContext db) : IRequestHandler<RunPayrollCommand, PayRunResult>
{
    public async Task<PayRunResult> Handle(RunPayrollCommand cmd, CancellationToken ct) { /* ... */ }
}

[HttpPost("payruns")]
public async Task<IActionResult> Run(RunPayrollCommand cmd, ISender sender, CancellationToken ct)
    => Ok(await sender.Send(cmd, ct));
```

Both are testable. The first lets you press F12 on `RunAsync` and land in the code. The second lands you on `ISender.Send`, and you then search for the handler by type name. That navigation cost is paid every day by every developer on the project.

### Why it was skipped here

1. **The decoupling is not real decoupling.** The controller still needs `RunPayrollCommand`, which belongs to exactly one handler. You swapped a compile-time dependency for a runtime lookup. Calling an interface already gives the controller what it needs: it does not know the implementation.
2. **ASP.NET Core already has a pipeline.** Validation, logging, exception mapping and auth can sit in endpoint filters, action filters and middleware. Transactions belong in the service or a unit-of-work, where you can see them.
3. **Licence and cost.** From v13 (July 2025) MediatR is dual-licensed under RPL 1.5 and a Lucky Penny commercial licence. It is free for companies under US$5 million gross annual revenue, non-profits, education and non-production use, but a key is still expected and the library logs warnings without one. Paid tiers listed by reseller ComponentSource start around US$489 a year for 1 to 10 developers. PayrollAgent qualifies for free use today, but if it is sold to other businesses later, that is one more dependency to audit.
4. **Fewer moving parts for a learner.** Every abstraction you add is one you must explain in the code review and the interview. Add it when it pays for itself.

### When MediatR (or the pattern) is worth it

- **Many use cases and many developers**, where a strict one-handler-per-use-case rule keeps a big codebase uniform and stops services from growing into 3,000-line god classes.
- **Rich, shared pipeline behaviour** across hundreds of handlers: validation, auditing, idempotency keys, per-command authorisation, retries.
- **In-process notifications** (`INotification`) where one event has several independent handlers, such as “payroll approved” sending an email, writing an audit row and updating a dashboard cache.
- **Vertical slice architecture**, where each feature folder holds its request, handler, validator and endpoint.

Even then you have choices: write a 40-line dispatcher yourself, stay on MediatR 12.x (released before the licence change and bound by the licence it shipped with), pay for the commercial licence, or use alternatives such as Wolverine or source-generated mediators (for example `Mediator` by martinothamar), which avoid reflection at runtime.

### When to revisit it in PayrollAgent

Revisit if the Application layer passes about 50 use cases, if a second or third developer joins, or if the same validation, audit and transaction code starts repeating across services. That is a refactor of a few days, not a rewrite, because services already sit behind interfaces.

### Interview questions on this topic

**“Why didn’t you use MediatR in a Clean Architecture project?”** Clean Architecture is about the direction of dependencies, not about MediatR. The Api depends on Application interfaces, Application depends on Domain, Infrastructure implements Application’s interfaces. MediatR is one way to dispatch use cases; a service interface is another. I chose the one with less indirection because the app is small, and I would switch if the number of use cases or developers grew, or if cross-cutting behaviour started repeating.

**“Isn’t MediatR needed for CQRS?”** No. CQRS means separating the write model from the read model. You can do it with `IPayRunCommands` and `IPayRunQueries` interfaces, or with separate read queries that project straight to DTOs. MediatR only gives you a dispatch mechanism.

**“What’s the downside of MediatR?”** Hidden control flow: F12 does not reach the handler. Reflection-based handler discovery at startup. Behaviours that run on everything, so a slow logging behaviour slows every request. And, since 2025, a commercial licence for larger companies.

**“How would you do cross-cutting concerns without it?”** Middleware for exception-to-ProblemDetails mapping and correlation IDs; endpoint or action filters for validation; a decorator on the service interface (Scrutor’s `Decorate`) for logging or caching; EF Core’s `SaveChanges` or an explicit transaction in the service for the unit of work.

Sources: [AutoMapper and MediatR commercial editions launch](https://www.jimmybogard.com/automapper-and-mediatr-commercial-editions-launch-today/), [MediatR is going commercial](https://github.com/LuckyPennySoftware/MediatR/discussions/1105), [ComponentSource MediatR prices](https://www.componentsource.com/product/mediatr/prices).

## SQL Server in this app: connection, secrets, EF Core

PayrollAgent runs on SQL Server 2025 through EF Core 10’s SQL Server provider, connecting as a dedicated SQL login whose password lives in user secrets locally and in a secret store in production. Use SQL Server 2025 Standard Developer edition on your machine: it is free for development and matches the Standard edition a small business would actually license. Express is also free and now allows 50 GB per database (up from 10 GB), which is ample for a 50-employee payroll.

### Where each piece sits in Clean Architecture

- **Domain** has `Employee`, `SalaryStructure`, `PayRun`, `PayRunLine`. No EF Core reference.
- **Application** holds use cases and the interfaces they need. It never references `Microsoft.EntityFrameworkCore.SqlServer`.
- **Infrastructure** holds `PayrollDbContext`, entity configurations, migrations and the `UseSqlServer` call. It is the only project that knows the database is SQL Server.
- **Api** reads configuration and calls `AddInfrastructure(builder.Configuration)`.

So “could you swap the database?” has a concrete answer: change the provider package and one registration line in Infrastructure, regenerate migrations, and fix any raw SQL. Domain and Application do not change. That is the point of the dependency rule.

### The connection string, part by part

```text
Server=localhost;Database=PayrollAgent;User Id=payroll_app;Password=...;Encrypt=True;TrustServerCertificate=True;Application Name=PayrollAgent.Api;Max Pool Size=100;Connect Timeout=15
```

| Key | What it does | PayrollAgent value and why |
| --- | --- | --- |
| `Server` | Host, instance and port: `localhost`, `.\SQLEXPRESS`, `tcp:myserver,1433` | `localhost` for the default instance |
| `Database` (`Initial Catalog`) | Database opened on connect | `PayrollAgent` |
| `User Id`, `Password` | SQL authentication | A login that owns only this database, not `sa` |
| `Integrated Security=True` | Windows authentication instead of a password | Fine on your own PC; not portable to Linux containers or the cloud |
| `Encrypt` | TLS on the wire. Microsoft.Data.SqlClient defaults to `True` since version 4 | Keep `True` |
| `TrustServerCertificate` | Skip certificate validation | `True` locally only (self-signed cert). In production use a real certificate and remove it |
| `Application Name` | Shows in `sys.dm_exec_sessions` and Profiler. EF Core 10 now adds one for you if missing | `PayrollAgent.Api`, so you can tell your app from SSMS sessions |
| `Max Pool Size`, `Min Pool Size` | Client-side connection pool bounds, default max 100 | Default |
| `Connect Timeout` | Seconds to open a connection, default 15 | `15` |
| `MultipleActiveResultSets` | Several open readers on one connection | Leave off; it hides N+1 queries and costs a little |

The error you will hit first after a fresh install is “The certificate chain was issued by an authority that is not trusted”. That is `Encrypt=True` meeting a self-signed certificate; `TrustServerCertificate=True` is the local fix.

### Creating the login and database

```sql
CREATE LOGIN payroll_app WITH PASSWORD = 'choose-a-strong-one', CHECK_POLICY = ON;
CREATE DATABASE PayrollAgent;
GO
USE PayrollAgent;
CREATE USER payroll_app FOR LOGIN payroll_app;
ALTER ROLE db_owner ADD MEMBER payroll_app;      -- development only
```

In production, split it: the migration pipeline runs as a login with `db_ddladmin`, and the running API uses a login with only `db_datareader`, `db_datawriter` and `EXECUTE`. If the API is compromised, it cannot drop tables. That is least privilege, and interviewers like hearing it.

### User secrets: keeping the password out of Git

```powershell
dotnet user-secrets init --project src/PayrollAgent.Api
dotnet user-secrets set "ConnectionStrings:PayrollDb" "Server=localhost;Database=PayrollAgent;User Id=payroll_app;Password=...;Encrypt=True;TrustServerCertificate=True" --project src/PayrollAgent.Api
dotnet user-secrets list --project src/PayrollAgent.Api
```

`init` adds a `UserSecretsId` to the Api’s `.csproj`. The value is saved at `%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json`, outside the repo, as plain JSON. It is not encrypted; it is simply never committed. ASP.NET Core loads it only when `ASPNETCORE_ENVIRONMENT` is `Development`.

Configuration sources load in this order, each overriding the one before:

1. `appsettings.json`: no password here, ever.
2. `appsettings.Development.json`
3. User secrets (Development only)
4. Environment variables, such as `ConnectionStrings__PayrollDb` (double underscore stands for the colon)
5. Command-line arguments

The JWT signing key follows the same path. In Azure, the strongest answer is no password at all: `Authentication=Active Directory Managed Identity` in the connection string, so there is no secret to leak.

### The registration

```csharp
// PayrollAgent.Infrastructure/DependencyInjection.cs
public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
{
    var cs = config.GetConnectionString("PayrollDb")
             ?? throw new InvalidOperationException("ConnectionStrings:PayrollDb is missing");

    services.AddDbContext<PayrollDbContext>(options => options
        .UseSqlServer(cs, sql => sql
            .UseCompatibilityLevel(170)                  // SQL Server 2025; EF 10 defaults to 150 (2019)
            .EnableRetryOnFailure(maxRetryCount: 3)));   // retries transient errors

    return services;
}
```

Two details worth explaining. First, EF Core 10’s `UseSqlServer` assumes compatibility level 150 unless told otherwise, so it will not use SQL Server 2025 features such as the native `json` type; setting 170 opts in, and the database’s own compatibility level must match. Second, `EnableRetryOnFailure` retries transient faults, but it conflicts with transactions you open yourself: wrap them in `db.Database.CreateExecutionStrategy().ExecuteAsync(...)` so the whole unit is retried, not half of it.

### Mappings that matter for payroll

```csharp
builder.Property(e => e.MonthlyGross).HasPrecision(18, 2);   // decimal(18,2); never float, never money
builder.Property(e => e.JoiningDate);                          // DateOnly maps to date
builder.Property(e => e.Pan).HasMaxLength(10).IsUnicode(false); // varchar(10), not nvarchar(max)
builder.Property(p => p.RowVersion).IsRowVersion();            // rowversion for optimistic concurrency
```

EF’s default for a `string` is `nvarchar(max)`. That is a classic interview trap: `max` columns cannot be index key columns and are handled out of row when large, so always set a length.

### Migrations

```powershell
dotnet tool install --global dotnet-ef --version 10.*
dotnet ef migrations add InitialCreate --project src/PayrollAgent.Infrastructure --startup-project src/PayrollAgent.Api
dotnet ef database update --project src/PayrollAgent.Infrastructure --startup-project src/PayrollAgent.Api
dotnet ef migrations script --idempotent --output migrate.sql
```

Read each generated migration before applying it. In production, apply migrations from the deployment pipeline (the idempotent script or a migration bundle), not `Database.Migrate()` at startup, because two instances starting together will race and the API login should not have DDL rights anyway.

### Interview questions on this topic

**“What lifetime does DbContext have, and why?”** Scoped, one per request. It is not thread-safe and it tracks every entity it loads, so sharing it causes race conditions and memory growth. `AddDbContextPool` reuses instances to cut allocations, provided the context holds no per-request state.

**“How does ADO.NET connection pooling work?”** `Close` or `Dispose` returns the physical connection to a pool keyed by the exact connection string; `Open` takes an idle one. A pool exhaustion timeout usually means leaked connections (a missing `using`) or long-running queries, not a pool that is too small.

**“Where do you store connection secrets?”** Never in `appsettings.json` in Git. User secrets on a developer machine; Key Vault or environment variables in production; managed identity where the platform supports it, which removes the secret entirely.

Sources: [What’s new in SQL Server 2025](https://learn.microsoft.com/sql/sql-server/what-s-new-in-sql-server-2025?view=sql-server-ver17), [EF Core SQL Server provider: compatibility level](https://learn.microsoft.com/ef/core/providers/sql-server/), [Breaking changes in EF Core 10](https://learn.microsoft.com/ef/core/what-is-new/ef-core-10.0/breaking-changes).

## Indexing the payroll tables

Index for the queries the app actually runs, enforce business rules with unique indexes, and keep the clustered key narrow and ever-increasing. Every extra index speeds some reads and slows every insert, update and delete on that table.

### The mental model

- **Clustered index** = the table itself, stored as a B-tree in key order. One per table. Every nonclustered index carries the clustered key as its row locator, so a wide clustered key makes every other index wider.
- **Nonclustered index** = a separate B-tree of key columns plus a pointer back to the row. If the query needs columns the index lacks, SQL Server does a **key lookup** per row.
- **Covering index** = a nonclustered index whose keys plus `INCLUDE` columns hold everything the query needs, so no lookups.
- **Filtered index** = an index with a `WHERE`, smaller and cheaper, used only when the query’s filter matches.
- **Column order** in a composite key matters: equality columns first, then the range or sort column. An index on `(CompanyId, Year, Month)` helps `WHERE CompanyId = @c AND Year = @y`, but not `WHERE Month = @m` alone.

### PayrollAgent’s indexes, with the reason for each

| Table | Index | Query or rule it serves |
| --- | --- | --- |
| `Employees` | Unique `(CompanyId, EmployeeCode)` | Rule: an employee code is unique within a business |
| `Employees` | `(CompanyId, Status)` `INCLUDE (FullName, Department)` | Employee list screen filtered to active staff, without key lookups |
| `PayRuns` | Unique `(CompanyId, PeriodYear, PeriodMonth)` | Rule: one pay run per business per month. Two clicks on “Run payroll” cannot create two runs |
| `PayRunLines` | `(PayRunId)` `INCLUDE (EmployeeId, NetPay)` | Loading all lines of one run for the payslip and bank file |
| `SalaryStructures` | `(EmployeeId, EffectiveFrom DESC)` | “Which structure was in force on the 1st of the month?” |
| `Employees` | Unique filtered `(CompanyId, Pan) WHERE Pan IS NOT NULL` | A PAN appears once, but many new joiners have no PAN yet. A plain unique index would allow only one `NULL` |

In EF Core:

```csharp
builder.HasIndex(r => new { r.CompanyId, r.PeriodYear, r.PeriodMonth }).IsUnique();

builder.HasIndex(e => new { e.CompanyId, e.Status })
       .IncludeProperties(e => new { e.FullName, e.Department });

builder.HasIndex(e => new { e.CompanyId, e.Pan })
       .IsUnique()
       .HasFilter("[Pan] IS NOT NULL");
```

EF Core also creates an index on every foreign key by convention. SQL Server itself does not, which is a common cause of slow deletes and joins in hand-built schemas.

### Choosing the primary key

The clustered key should be narrow, unique, static and ever-increasing. For PayrollAgent, two sound choices:

- **`int` or `bigint` identity.** 4 or 8 bytes, perfectly sequential, best for the B-tree. The downside: IDs are guessable, so the API must check that the caller’s company owns the record (it must anyway).
- **`Guid`.** 16 bytes, can be generated in the app before saving. EF Core’s SQL Server provider generates *sequential* GUIDs for `Guid` keys by default, ordered the way SQL Server compares `uniqueidentifier`, so inserts stay at the end of the index.

A subtle trap: `Guid.CreateVersion7()` (.NET 9 and later) is time-ordered by its first bytes, but SQL Server sorts `uniqueidentifier` by its *last* six bytes first. A UUIDv7 is therefore not sequential in a SQL Server clustered index and causes page splits. On SQL Server, prefer EF’s default or `NEWSEQUENTIALID()`.

### Maintenance

- Statistics drive the optimiser’s row estimates. Auto-update is on by default; after a big import, run `UPDATE STATISTICS`.
- Fragmentation matters far less on SSDs than it used to. Rebuilding indexes on a schedule “because 30%” is a legacy habit; stale statistics cause more bad plans than fragmentation does.
- Find unused and missing indexes with `sys.dm_db_index_usage_stats` and `sys.dm_db_missing_index_details`, but treat missing-index suggestions as hints, not orders: they ignore existing indexes and often suggest near-duplicates.

### Interview questions on this topic

**“Clustered versus nonclustered?”** The clustered index is the table, sorted by its key, one per table. A nonclustered index is a separate structure with a pointer back, either the clustered key or a row ID on a heap. Range scans on the clustered key are cheap; lookups from a nonclustered index cost one extra seek per row.

**“When would you not add an index?”** On a write-heavy table where the read is rare, on low-selectivity columns alone (a `Status` with three values), or when an existing index already leads with the same columns. Each index adds write cost, log volume and memory.

**“How do you enforce ‘one pay run per month’ safely under concurrency?”** A unique index on `(CompanyId, PeriodYear, PeriodMonth)`. Checking in code first is a race: two requests both see no run and both insert. The database constraint is the only reliable guard; the app catches the duplicate-key error (2601 or 2627) and returns 409 Conflict.

## Reading execution plans

An execution plan is the optimiser’s chosen recipe for a query. Reading the *actual* plan, and comparing estimated rows with actual rows, explains most slow queries in minutes.

### How to get one

1. Capture the SQL EF Core sends (see the Debugging section) and paste it into SSMS with its parameters declared.
2. Press Ctrl+M (Include Actual Execution Plan) and run it.
3. Run `SET STATISTICS IO, TIME ON;` first, so the Messages tab shows logical reads per table and CPU time. Logical reads are the most stable measure of query cost; elapsed time depends on what else the server is doing.

Read the graphical plan right to left and top to bottom: data flows from the access operators on the right towards the `SELECT` on the left. Arrow thickness is row count.

### What to look for

| You see | It means | Typical fix |
| --- | --- | --- |
| Index Seek | Jumped straight to the matching key range | Nothing; this is the goal for selective queries |
| Index or Table Scan | Read the whole index or table | Fine for small tables or when most rows are needed; otherwise add or fix an index |
| Key Lookup with a Nested Loops join | Index found the rows, then went back to the clustered index per row for missing columns | Add those columns to `INCLUDE`, or select fewer columns |
| Estimated rows far from actual rows | The optimiser guessed wrong, so it may have picked the wrong join or memory grant | Update statistics; look for parameter sniffing or non-sargable predicates |
| `CONVERT_IMPLICIT` on a column | Types differ, usually an `nvarchar` parameter against a `varchar` column, which can turn a seek into a scan | Map the property with `IsUnicode(false)` so EF sends `varchar` |
| Yellow warning triangle on Sort or Hash | Memory grant too small, spilled to tempdb | Fix the estimate (statistics), or remove the sort with an index in the right order |
| Hash Match join on small inputs | Missing index on the join column, or bad estimates | Index the foreign key; check estimates |

### Sargability

A predicate is *sargable* when SQL Server can use an index seek for it. Wrapping the column in a function breaks that:

```sql
-- Not sargable: function on the column, scans every row
WHERE YEAR(PaidOn) = 2026
-- Sargable: range on the bare column, can seek
WHERE PaidOn >= '2026-01-01' AND PaidOn < '2027-01-01'
```

In LINQ the same rule applies: `e.FullName.ToLower() == name` produces `LOWER([FullName]) = @name` and scans. With SQL Server’s default case-insensitive collation you do not need `ToLower` at all.

### Parameter sniffing

EF Core always sends parameterised SQL, so SQL Server compiles a plan once and reuses it. The plan is optimised for the parameter values of the *first* call. If PayrollAgent later serves one business with 5 employees and another with 5,000, a plan built for the small one (nested loops, small memory grant) can be terrible for the large one.

Symptoms: a query is fast in SSMS and slow from the app, or slow only for certain businesses. Fixes, in the order to try them:

1. Confirm it with Query Store (on by default for new databases since SQL Server 2022): one query, several plans, very different durations.
2. Force the good plan in Query Store. No code change, reversible.
3. Use compatibility level 160 or higher, which enables Parameter Sensitive Plan optimisation: SQL Server keeps several plans for skewed parameters automatically.
4. As a last resort, `OPTION (RECOMPILE)` on that one query, paying compile cost on every call.

`dbcc freeproccache` makes the problem disappear and proves nothing; avoid it in production.

### Tagging EF queries so you can find them

```csharp
var lines = await db.PayRunLines
    .TagWith("PayRun: load lines for payslips")
    .Where(l => l.PayRunId == payRunId)
    .Select(l => new PayslipLineDto(l.EmployeeId, l.NetPay))
    .ToListAsync(ct);
```

The tag appears as a comment at the top of the SQL, so you can search for it in Query Store, Extended Events or the plan cache.

### Interview questions on this topic

**“A query is fast in SSMS and slow from the application. Why?”** Usually parameter sniffing combined with different `SET` options: SSMS runs with `ARITHABORT ON` by default and ADO.NET with it off, so they get separate cached plans. The app’s plan was compiled for unusual parameter values. Compare both plans in Query Store, then force a plan or fix the skew.

**“How do you approach a slow query?”** Reproduce it with real parameters, get the actual plan and `STATISTICS IO`, find the operator with the most reads or the biggest estimate-versus-actual gap, fix that one thing (an index, a sargable predicate, fresher statistics), and measure again. Change one thing at a time.

**“Seek always better than scan?”** No. If the query needs most of the table, a scan reads pages sequentially and beats thousands of seeks plus key lookups. The optimiser chooses a scan on purpose when the estimate says many rows qualify.

Sources: [Query Store on by default and editions features, SQL Server 2025](https://learn.microsoft.com/sql/sql-server/editions-and-components-of-sql-server-2025?view=sql-server-ver17).

## Isolation levels, locking and the pay-run approval problem

PayrollAgent should turn on Read Committed Snapshot Isolation (RCSI) for the database, use optimistic concurrency (`rowversion`) for edits, and rely on unique constraints, not code checks, for rules like “one pay run per month”. That combination removes reader-writer blocking and catches lost updates without long-held locks.

### The isolation levels

| Level | Dirty read | Non-repeatable read | Phantom | How it works | Where it fits |
| --- | --- | --- | --- | --- | --- |
| Read Uncommitted (`NOLOCK`) | Yes | Yes | Yes | No shared locks | Almost never. Can also skip or double-count rows during page splits |
| Read Committed (default, locking) | No | Yes | Yes | Shared locks held only while each row is read | On-premises default; readers and writers block each other |
| Read Committed Snapshot (RCSI) | No | Yes | Yes | Reads the last committed version of each row from the version store | Recommended default for OLTP apps; Azure SQL Database has it on by default |
| Repeatable Read | No | No | Yes | Shared locks held to the end of the transaction | Rare; blocks writers for the whole transaction |
| Snapshot | No | No | No | Whole transaction sees data as of its start; update conflicts raise error 3960 | Long consistent reports, such as a month-end payroll register |
| Serializable | No | No | No | Key-range locks block inserts into the range read | Rules a constraint cannot express; costly and deadlock-prone |

### Why RCSI for this app

Under the default locking Read Committed, a long pay-run calculation that updates 50 `PayRunLines` holds exclusive locks, and the dashboard query reading those lines waits. With RCSI, the dashboard reads the last committed version and does not wait; writers still block writers.

```sql
ALTER DATABASE PayrollAgent SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
```

The cost: each modified row gets a 14-byte version pointer, and old versions are kept (in tempdb, or in the database itself when Accelerated Database Recovery is on) until no transaction needs them. A forgotten open transaction makes the version store grow. For a 50-employee payroll this cost is negligible.

The behaviour change to know: under RCSI, a read inside a transaction can see data that a concurrent transaction is about to change. If you read a value and then update based on it (read-modify-write), you need optimistic concurrency or an `UPDLOCK`, exactly as below.

### Locks in one paragraph

SQL Server takes shared (S) locks to read under locking isolation, update (U) locks while finding rows to change, and exclusive (X) locks to change them, at row, page or table level, with intent locks (IS, IX) on the levels above. When one statement holds about 5,000 locks on an object, SQL Server tries to escalate to a table lock, which is why a big unbatched `UPDATE` can freeze a whole table. Batch large updates in chunks of a few thousand rows.

### The pay-run approval problem

Two admins open the same draft pay run. Admin A changes an employee’s bonus; admin B approves the run a second later, based on the old numbers. That is a **lost update**, and it is the concurrency bug most likely to matter in payroll.

Optimistic concurrency fixes it without holding locks:

```csharp
public class PayRun
{
    public Guid Id { get; set; }
    public PayRunStatus Status { get; set; }
    public byte[] RowVersion { get; set; } = [];   // mapped with IsRowVersion()
}

// Approve
try
{
    payRun.Approve(approvedBy, clock.UtcNow);       // domain rule: only Draft can be approved
    await db.SaveChangesAsync(ct);
}
catch (DbUpdateConcurrencyException)
{
    return Results.Conflict("This pay run changed since you opened it. Reload and review.");
}
```

EF Core adds `WHERE [Id] = @id AND [RowVersion] = @originalVersion` to the `UPDATE`. If admin A saved in between, zero rows match and EF throws. The client sends back the `RowVersion` it read (as an ETag or a field), so the check covers the whole time the screen was open, not just the request.

Use a pessimistic lock only for a short critical section where waiting is better than failing, such as allocating the next payslip number. Even there a `SEQUENCE` object is simpler and never blocks.

### Deadlocks

A deadlock is two transactions each holding a lock the other needs. SQL Server picks a victim, rolls it back and raises error 1205. Prevent them by touching tables in the same order everywhere, keeping transactions short, and indexing so updates do not scan and lock extra rows. Handle the rest by retrying: EF Core’s `EnableRetryOnFailure` treats 1205 as transient. Capture the deadlock graph from the built-in `system_health` Extended Events session to see exactly which statements collided.

### Interview questions on this topic

**“Why not just use NOLOCK?”** It reads uncommitted data that may be rolled back, and during page splits it can read a row twice or miss it. For payroll totals that is unacceptable. RCSI gives non-blocking reads of committed data, which is what people actually wanted from `NOLOCK`.

**“Difference between RCSI and Snapshot isolation?”** RCSI gives each *statement* a consistent view and changes the default behaviour of Read Committed for everyone. Snapshot gives the whole *transaction* one view, must be requested per transaction, and raises update-conflict error 3960 instead of silently overwriting.

**“How would you prevent two people approving the same pay run?”** A `rowversion` concurrency token and a status check in the domain method, so the second save fails with a concurrency exception and the API returns 409. I would not hold a database lock while a human looks at a screen.

**“What does SaveChanges do about transactions?”** It wraps all pending inserts, updates and deletes in one transaction by default. For work spanning several `SaveChanges` calls, or including raw SQL, open an explicit transaction, inside an execution strategy when retries are enabled.

## Debugging EF Core’s generated SQL

Always look at the SQL EF Core actually sends before you guess why something is slow or wrong. There are four ways to see it, from quickest to most powerful.

### 1. Log every command in Development

```json
// appsettings.Development.json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.EntityFrameworkCore.Database.Command": "Information"
    }
  }
}
```

Each query then appears in the console with its duration, for example `Executed DbCommand (12ms) [Parameters=[@payRunId='?' (DbType = Guid)] ...]`. Parameter values show as `?` until you opt in:

```csharp
if (env.IsDevelopment())
{
    options.EnableSensitiveDataLogging()   // real parameter values in logs
           .EnableDetailedErrors();        // which column failed to materialise
}
```

Never turn on sensitive data logging in production. In this app it would write salaries, PANs and bank account numbers into the logs.

### 2. See one query without running it

```csharp
var query = db.Employees
    .Where(e => e.CompanyId == companyId && e.Status == EmployeeStatus.Active)
    .OrderBy(e => e.FullName);

Console.WriteLine(query.ToQueryString());   // full SQL with DECLARE lines for parameters
```

Paste the output straight into SSMS and get the actual execution plan.

### 3. Log only slow queries, in every environment

```csharp
public sealed class SlowQueryInterceptor(ILogger<SlowQueryInterceptor> log) : DbCommandInterceptor
{
    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData data, DbDataReader result, CancellationToken ct = default)
    {
        if (data.Duration.TotalMilliseconds > 500)
            log.LogWarning("Slow query {Ms} ms: {Sql}", data.Duration.TotalMilliseconds, command.CommandText);
        return ValueTask.FromResult(result);
    }
}
// registration: options.AddInterceptors(sp.GetRequiredService<SlowQueryInterceptor>())
```

This logs the SQL text without parameter values, so it is safe in production and points you straight at what to tune.

### 4. Watch from the server side

- **Extended Events** (SQL Profiler’s replacement): a session on `sql_batch_completed` and `rpc_completed`, filtered on `client_app_name = 'PayrollAgent.Api'`, shows every call from the app with duration and reads. SSMS’s XEvent Profiler gives you this in two clicks.
- **What is running right now:**

```sql
SELECT r.session_id, r.status, r.wait_type, r.blocking_session_id,
       r.total_elapsed_time, t.text
FROM sys.dm_exec_requests AS r
CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) AS t
WHERE r.session_id <> @@SPID;
```

A non-zero `blocking_session_id` tells you who is blocking whom.

- **Query Store** in SSMS (Database, Query Store, Top Resource Consuming Queries) shows the worst queries over time and their plan history.

### EF Core problems you will meet

| Symptom | Cause | Fix |
| --- | --- | --- |
| 51 queries to show 50 employees | N+1: a loop touches a navigation property, or a query per row | Load in one query with `Include` or, better, a `Select` projection |
| One query returns 50 x 12 x 30 rows | Cartesian explosion from several collection `Include`s | `AsSplitQuery()`, or project only what the screen needs |
| Read endpoints use lots of memory | Change tracking on read-only queries | `AsNoTracking()` or project to DTOs |
| `InvalidOperationException: could not be translated` | LINQ that SQL cannot express, such as a C# method in `Where` | Rewrite with translatable operators, or filter after `ToListAsync` on a small set |
| Many plans for the same `Contains` query | Varying list sizes | EF Core 10 now sends one parameter per list item; batch very large lists |

### SQL Server errors you will meet

| Error | Meaning | What to do |
| --- | --- | --- |
| 2627, 2601 | Duplicate key on a unique constraint or index | Expected for business rules: return 409 Conflict |
| 547 | Foreign key or check constraint violated | Validate input; check delete order |
| 1205 | Deadlock victim | Retry (the execution strategy does), then fix access order |
| -2 (timeout) | Command timeout, 30 seconds by default | Look at the plan and blocking first; raising the timeout hides the problem |
| 18456 | Login failed | The state number in the SQL Server error log says why: wrong password, disabled login, no database access, or SQL authentication turned off |
| 2628 | String would be truncated, with the column named | Raise the column length or validate input length |
| Error 26 or 40 on connect | Server not found | SQL Server service stopped, TCP disabled in Configuration Manager, or SQL Browser off for a named instance |
| “certificate chain was issued by an authority that is not trusted” | `Encrypt=True` against a self-signed certificate | `TrustServerCertificate=True` locally only |

### Interview questions on this topic

**“How do you find N+1 queries in an EF Core app?”** Turn on command logging and count queries per request, or watch for the same SQL repeated with different parameters. Fix it with a projection that loads what the endpoint needs in one round trip. Lazy loading is off by default in EF Core, which helps, but loops calling the database still cause it.

**“How would you debug a production slowdown with no access to the app’s logs?”** From the server: `sys.dm_exec_requests` for what is running and blocked, wait statistics for what the server is waiting on, Query Store for which query regressed and when its plan changed, and an Extended Events session filtered to the app name.

**“When would you drop down from EF Core to raw SQL or Dapper?”** For reports and bulk operations where LINQ produces poor SQL, or for features EF does not map, such as table-valued parameters. Keep it in Infrastructure behind the same interfaces, parameterised with `FromSql` or Dapper parameters, never string concatenation.

Sources: [Framework feature support matrix for Microsoft SQL](https://learn.microsoft.com/sql/connect/framework-feature-matrix?view=sql-server-ver17), [Breaking changes in EF Core 10](https://learn.microsoft.com/ef/core/what-is-new/ef-core-10.0/breaking-changes).

# Appendix: PostgreSQL, for later

The app uses SQL Server for now. These notes are kept for when PostgreSQL comes back on the table; nothing above depends on them.

## PostgreSQL for a SQL Server developer

Most of your SQL Server knowledge transfers: relational design, indexes, execution plans, transactions and isolation levels all work the same way in principle. What changes are a handful of engine-level differences, and those are exactly what interviewers probe.

An honest note first: SQL Server was the lower-risk choice for you, because you already know how to run and debug it. PostgreSQL is a sound choice for this app (free at any size, first-class in Npgsql and EF Core, cheap on every cloud), and knowing both makes you more employable. The price is a learning curve on the operational side, which this guide is here to shorten.

### The differences that matter

| Area | SQL Server (what you know) | PostgreSQL (what changes) | Why it matters for PayrollAgent |
| --- | --- | --- | --- |
| Identifier case | Case-insensitive by default collation; `[Employees]` | Unquoted names fold to lowercase; `"Employees"` in quotes keeps case and must then always be quoted | EF Core quotes everything, so `"Employees"` works from EF but `SELECT * FROM Employees` in psql fails. See Debugging. |
| String comparison | Usually case-insensitive (`SQL_Latin1_General_CP1_CI_AS`) | Case-sensitive by default | `WHERE email = 'A@x.com'` will not match `a@x.com`. Normalise emails, or use `citext` or a non-deterministic collation. |
| Concurrency | Locking by default; readers block writers unless RCSI or snapshot is on | MVCC always: every update writes a new row version; readers never block writers | No `NOLOCK` habit needed. Old row versions must be cleaned by VACUUM. |
| Cleanup | Ghost cleanup, index rebuilds | Autovacuum removes dead row versions and updates statistics | Leave autovacuum on. A table updated heavily (pay-run lines during a run) can bloat if it is tuned off. |
| Clustered index | Table is usually stored in clustered-index order | No clustered indexes: tables are heaps, every index is secondary | Primary key choice affects storage less. UUIDv7 keys are still better than random UUIDs for index locality. |
| Auto-number | `IDENTITY`, `SEQUENCE` | `GENERATED ... AS IDENTITY` (Npgsql’s default) or sequences | Same idea, different syntax. |
| DDL in transactions | Mostly transactional | Fully transactional, including `CREATE TABLE`, `ALTER TABLE` | A failed EF migration rolls back cleanly instead of leaving half a schema. |
| Dates | `datetime2`, `datetimeoffset` | `timestamp` (no zone) and `timestamptz` (stored as UTC) | Npgsql maps `DateTime` with `Kind=Utc` to `timestamptz` and refuses `Local` or `Unspecified`. Use UTC everywhere, `DateOnly` for pay periods and joining dates. |
| Money | `money`, `decimal(p,s)` | `numeric(p,s)`; avoid the `money` type | Store salary amounts as `numeric(18,2)`, never `float`. |
| Text | `nvarchar(n)`, `nvarchar(max)` | `text` and `varchar(n)` perform the same; everything is UTF-8 | Use `varchar(n)` only where a length is a real business rule, such as a 10-character PAN. |
| Connections | Thread per connection; thousands are fine | One OS process per connection; a few hundred is the practical ceiling | Connection pooling matters more. Npgsql pools in the app; PgBouncer pools in front of the server at scale. |
| Jobs | SQL Agent | No built-in agent; use `pg_cron` or the app (a hosted service) | Scheduled pay-run reminders belong in .NET, not the database. |
| Auth | Windows auth or SQL logins | Roles with passwords (SCRAM-SHA-256); rules in `pg_hba.conf` | You will always use a username and password locally. |
| JSON | `nvarchar` plus `JSON_VALUE` (native `json` type in SQL Server 2025) | `jsonb`: binary, indexable with GIN | Good for an audit trail of a pay run’s inputs. |

### Interview questions on this topic

**“How does MVCC in PostgreSQL differ from SQL Server’s snapshot isolation?”** Both give readers a consistent snapshot without blocking writers. SQL Server keeps old row versions in tempdb’s version store and only when RCSI or snapshot is enabled. PostgreSQL always keeps old versions in the table itself, marked with transaction IDs, so the cost moves to VACUUM, which must remove dead versions and prevent transaction-ID wraparound.

**“Why would you pick PostgreSQL over SQL Server?”** No licence cost at any scale, strong extensions (PostGIS, pg\_trgm, pgvector), `jsonb`, transactional DDL, and every cloud offers it managed. I would pick SQL Server when the company already runs it, needs deep Windows or Active Directory integration, or relies on SSIS, SSRS or SQL Agent.

**“What happens when you open too many connections?”** Each connection is a server process using memory. Past a few hundred, context switching and memory pressure hurt throughput. Fix it with client-side pooling (Npgsql does this per connection string), a small `Max Pool Size`, and PgBouncer in transaction mode when many app instances share one database.

## Installing PostgreSQL on Windows and picking tools

Install PostgreSQL 18 (18.7, released 12 November 2026) with the EDB Windows installer, and use pgAdmin plus psql. PostgreSQL 19 came out on 19 November 2026, but a .0 major release usually gets its first bug-fix round about three months later, and Npgsql 10 (the provider for .NET 10) documents PostgreSQL 18 features. Stay on 18 for now and plan the move to 19 after 19.1 or 19.2.

### Option A: native install (closest to what you know)

1. Download the Windows x64 installer for 18.x from postgresql.org’s Windows download page (it links to EDB).
2. Keep the components PostgreSQL Server, pgAdmin 4 and Command Line Tools. Skip Stack Builder.
3. Set a password for the `postgres` superuser. This is the equivalent of `sa`; do not use it from the app.
4. Keep port 5432 (SQL Server’s 1433) and the default locale.
5. Add `C:\Program Files\PostgreSQL\18\bin` to your PATH so `psql` works in any terminal.

It runs as the Windows service `postgresql-x64-18`. Data and server logs sit under `C:\Program Files\PostgreSQL\18\data`, with logs in `data\log`. Settings are in `postgresql.conf` (server settings) and `pg_hba.conf` (who may connect, from where, with which auth method).

Then create an app role and database, the way you would create a SQL login and database:

```sql
-- run in psql as postgres:  psql -U postgres
CREATE ROLE payroll_app WITH LOGIN PASSWORD 'choose-a-strong-one';
CREATE DATABASE payrollagent OWNER payroll_app;
```

The app connects as `payroll_app`, which owns its own database and nothing else. That is least privilege, and it is an easy point to make in an interview.

### Option B: Docker (closer to how it runs in production)

```powershell
docker run --name payroll-pg -e POSTGRES_USER=payroll_app -e POSTGRES_PASSWORD=dev-only -e POSTGRES_DB=payrollagent -p 5432:5432 -v payroll-pg-data:/var/lib/postgresql/data -d postgres:18
```

The gain is a throwaway, versioned server identical on every machine. The cost is learning Docker volumes at the same time as PostgreSQL. With Docker Desktop already installed, B is quicker; otherwise start with A.

### Tools compared with what you use today

| You use today | PostgreSQL equivalent | Use it for |
| --- | --- | --- |
| SSMS | pgAdmin 4 (installed with the server) | Browsing objects, running queries, graphical EXPLAIN, server activity dashboard |
| sqlcmd | psql | Fast scripted work, `\d` to describe tables, `\timing`, `\x` for wide rows |
| Azure Data Studio | VS Code with Microsoft’s PostgreSQL extension | Azure Data Studio was retired on 28 February 2026. Microsoft points PostgreSQL users to this extension. |
| Profiler or Extended Events | `log_min_duration_statement`, `pg_stat_statements`, EF Core logging | Finding slow and frequent queries |
| Activity Monitor, `sp_who2` | `pg_stat_activity` | Who is connected, what is running, what is blocked |

The psql commands you will use daily:

```text
psql -h localhost -U payroll_app -d payrollagent
\l            list databases          (sys.databases)
\c dbname     switch database         (USE dbname)
\dt           list tables             (sys.tables)
\d "Employees"  describe a table       (sp_help)
\x            toggle expanded rows
\timing       show query time
\q            quit
```

DBeaver (free) and JetBrains DataGrip also work well if you want one tool for both SQL Server and PostgreSQL.

### Interview questions on this topic

**“What is pg\_hba.conf?”** The host-based authentication file. Each line says which database, which user, from which address range, may connect with which method (`scram-sha-256`, `peer`, `cert`). It is the first place to look when a connection is refused with “no pg\_hba.conf entry for host”.

**“How do you upgrade a major version?”** Major versions change the on-disk format, so you run `pg_upgrade` (fast, in place) or dump and restore with `pg_dump` and `pg_restore`, or use logical replication for near-zero downtime. Minor versions (18.6 to 18.7) are just a binary swap and restart.

## Connection strings, part by part

A PostgreSQL connection string is the same idea as a SQL Server one: semicolon-separated `key=value` pairs that a client library (here Npgsql) parses. The keys differ, and there is no Windows authentication by default.

The two side by side, for PayrollAgent’s local database:

```text
SQL Server:  Server=localhost,1433;Database=PayrollAgent;User Id=payroll_app;Password=...;Encrypt=True;TrustServerCertificate=True;Max Pool Size=100;Connect Timeout=15
PostgreSQL:  Host=localhost;Port=5432;Database=payrollagent;Username=payroll_app;Password=...;Maximum Pool Size=100;Timeout=15;Command Timeout=30;Application Name=PayrollAgent.Api;Include Error Detail=true
```

| Npgsql key | SQL Server equivalent | What it does | PayrollAgent value |
| --- | --- | --- | --- |
| `Host` | `Server` | Server name or IP. A comma-separated list gives failover hosts. | `localhost` |
| `Port` | `,1433` after the server name | TCP port, default 5432 | `5432` |
| `Database` | `Database` / `Initial Catalog` | Database to open. Lowercase avoids quoting headaches in psql. | `payrollagent` |
| `Username`, `Password` | `User Id`, `Password` | PostgreSQL role and its password | `payroll_app` and a secret |
| `SSL Mode` | `Encrypt` | `Disable`, `Prefer`, `Require`, `VerifyCA`, `VerifyFull`. Only the Verify modes check the certificate. | Default locally; `VerifyFull` in the cloud |
| `Pooling` | `Pooling` | Client-side pool, on by default | `true` |
| `Minimum Pool Size`, `Maximum Pool Size` | `Min Pool Size`, `Max Pool Size` | Pool bounds; max defaults to 100 | Default; lower it if the server is small |
| `Timeout` | `Connect Timeout` | Seconds to wait to open a connection, default 15 | `15` |
| `Command Timeout` | `CommandTimeout` on the command | Seconds before a query is cancelled, default 30 | `30`; a long pay-run report may set its own |
| `Application Name` | `Application Name` | Shows in `pg_stat_activity`, so you can tell your app from pgAdmin | `PayrollAgent.Api` |
| `Include Error Detail` | (no direct equivalent) | Puts row values into exception messages | `true` in development only: it can leak salaries or PANs into logs |
| `Search Path` | Default schema of the user | Schema list used for unqualified names | Leave unset; EF uses `public` |

Two things to unlearn:

- **`TrustServerCertificate=True` has no direct twin.** In Npgsql, `SSL Mode=Require` encrypts but does not validate the certificate; `VerifyFull` encrypts and validates the server’s name. Use `VerifyFull` against a cloud database.
- **The pool is keyed by the exact connection string.** Two strings that differ by one space create two pools. Build the string once, from configuration, and reuse it.

In the cloud you will often get a URI instead, such as `postgresql://user:pass@host:5432/db?sslmode=require`. Npgsql does not parse URIs; convert it to the key-value form.

### Interview questions on this topic

**“How does connection pooling work in ADO.NET, and how would you size it?”** Closing a connection returns it to a pool keyed by the connection string; opening one takes an idle one if available. Size the pool so that app instances times `Maximum Pool Size` stays under the server’s `max_connections` (100 by default) minus a margin for admin tools. If you need more concurrency than that, put PgBouncer in front and keep pools small.

**“Where do you keep the password?”** Never in `appsettings.json` in Git. Locally in user secrets, in production in environment variables injected from a secret store (Azure Key Vault, AWS Secrets Manager) or, better, passwordless auth with a managed identity where the cloud supports it.

## EF Core and Npgsql in this app, and user secrets

EF Core does not talk to PostgreSQL itself. It builds a query model and hands it to a provider, `Npgsql.EntityFrameworkCore.PostgreSQL`, which turns LINQ into PostgreSQL SQL and uses the Npgsql ADO.NET driver underneath. For .NET 10 the matching provider line is 10.x (10.0.4 as of 20 November 2026). Version 11.0 also exists, but it targets .NET 11 and EF Core 11, so do not upgrade to it while the app is on .NET 10.

### Where each piece sits in Clean Architecture

- **Domain** has `Employee`, `SalaryStructure`, `PayRun`. No EF Core reference at all.
- **Application** defines the interfaces and use cases. It may reference `Microsoft.EntityFrameworkCore` for `DbSet` if you accept that trade-off, but never Npgsql.
- **Infrastructure** holds `PayrollDbContext`, the entity configurations, migrations and the `UseNpgsql` call. This is the only project that knows the database is PostgreSQL.
- **Api** reads configuration and calls `AddInfrastructure(builder.Configuration)`.

That split is the answer to “could you move to SQL Server later?”: change the provider package and the `UseNpgsql` line in Infrastructure, regenerate migrations, and fix the few raw SQL queries. Domain and Application do not change.

### The registration

```csharp
// PayrollAgent.Infrastructure/DependencyInjection.cs
public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
{
    var cs = config.GetConnectionString("PayrollDb")
             ?? throw new InvalidOperationException("ConnectionStrings:PayrollDb is missing");

    services.AddDbContext<PayrollDbContext>(options => options
        .UseNpgsql(cs, npgsql => npgsql
            .SetPostgresVersion(18, 0)        // lets the provider use PostgreSQL 18 features
            .EnableRetryOnFailure(3))         // retries transient network errors
        .UseSnakeCaseNamingConvention());     // optional, see below

    return services;
}
```

**The snake\_case choice.** By default EF creates `"Employees"."FirstName"`, quoted and mixed case, so in psql you must type the quotes every time. The `EFCore.NamingConventions` package maps names to `employees.first_name`, which is how PostgreSQL people write SQL. It is a decision for the build thread, and it must be made before the first migration, because changing it later renames every table and column.

### Mappings worth knowing for payroll

```csharp
builder.Property(e => e.MonthlyGross).HasPrecision(18, 2);   // numeric(18,2), never float
builder.Property(e => e.JoiningDate);                          // DateOnly maps to date
builder.Property(e => e.Pan).HasMaxLength(10);                 // varchar(10): a real business rule
builder.Property(p => p.Version).IsRowVersion();               // uint Version maps to PostgreSQL's xmin
```

The last line is optimistic concurrency. Every PostgreSQL row has a hidden `xmin` column that changes on each update. Mapped as a row version, it stops two admins approving the same pay run at once: the second `SaveChanges` throws `DbUpdateConcurrencyException`. It plays the role of SQL Server’s `rowversion` without adding a column.

### Migrations

```powershell
dotnet tool install --global dotnet-ef --version 10.*
dotnet ef migrations add InitialCreate --project src/PayrollAgent.Infrastructure --startup-project src/PayrollAgent.Api
dotnet ef database update --project src/PayrollAgent.Infrastructure --startup-project src/PayrollAgent.Api
dotnet ef migrations script --idempotent --output migrate.sql   # for production review
```

Read each generated migration before applying it. In production, apply migrations from the deployment pipeline (an idempotent script or a migration bundle), not with `Database.Migrate()` at app start, because two instances starting together will race.

### User secrets: keeping the password out of Git

```powershell
dotnet user-secrets init --project src/PayrollAgent.Api
dotnet user-secrets set "ConnectionStrings:PayrollDb" "Host=localhost;Port=5432;Database=payrollagent;Username=payroll_app;Password=..." --project src/PayrollAgent.Api
dotnet user-secrets list --project src/PayrollAgent.Api
```

`init` adds a `UserSecretsId` to the Api’s `.csproj`. The value is stored outside the repo, at `%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json`, as plain JSON. It is not encrypted; it is simply never committed. ASP.NET Core loads it only when `ASPNETCORE_ENVIRONMENT` is `Development`.

Configuration sources load in this order, and each later one overrides the earlier:

1. `appsettings.json`: keep a connection string here with no password, or none at all.
2. `appsettings.Development.json`
3. User secrets (Development only)
4. Environment variables, for example `ConnectionStrings__PayrollDb` (double underscore replaces the colon)
5. Command-line arguments

The JWT signing key follows the same path: user secrets locally, a secret store in production.

### Interview questions on this topic

**“What lifetime does a DbContext have, and why?”** Scoped: one per HTTP request. It is not thread-safe and it tracks entities, so sharing it across requests causes corruption and memory growth. `AddDbContextPool` reuses context instances to save allocation, at the cost of not allowing per-request state in the context.

**“How do you stop EF Core being slow?”** Use `AsNoTracking` or project to DTOs with `Select` for reads, avoid N+1 by loading related data in the same query, page large lists, add indexes for the filters you use, and look at the generated SQL. For bulk changes, `ExecuteUpdateAsync` and `ExecuteDeleteAsync` run one statement without loading rows.

**“How do you handle concurrent edits?”** Optimistic concurrency with a row version (`xmin` in PostgreSQL, `rowversion` in SQL Server), catching `DbUpdateConcurrencyException` and returning 409 Conflict. Pessimistic locks (`SELECT ... FOR UPDATE`) only for short critical sections, such as allocating the next payslip number.

Sources: [Npgsql EF Core 10.0 release notes](https://www.npgsql.org/efcore/release-notes/10.0.html), [NuGet: Npgsql.EntityFrameworkCore.PostgreSQL](https://www.nuget.org/packages/Npgsql.EntityFrameworkCore.PostgreSQL/10.0.3).
