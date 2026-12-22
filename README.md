# PayrollAgent

A payroll and employee-records API for small businesses in India (under 50
employees), built with .NET 10, Clean Architecture, SQL Server and
ASP.NET Core Identity with JWT. The UI comes later.

- What the MVP covers and the statutory rules it uses: [docs/MVP-SPEC.md](docs/MVP-SPEC.md)
- How it's built, why, and how to run and debug it: [docs/LEARNING-NOTES.md](docs/LEARNING-NOTES.md)

## Quick start (Windows)

You need the .NET 10 SDK and SQL Server (Developer, Express or LocalDB).

```powershell
git clone https://github.com/karanyadav4/PayrollAgent.git
cd PayrollAgent
dotnet build
dotnet run --project src/PayrollAgent.Api
```

Open http://localhost:5080/swagger (Swagger UI; Scalar is at /scalar) to try the API, or open
`src/PayrollAgent.Api/PayrollAgent.Api.http` in Visual Studio and send the
requests in order. The database is created on first run. If you don't use a
default SQL Server instance, change `ConnectionStrings:Default` in
`src/PayrollAgent.Api/appsettings.Development.json`.

## Projects

| Project | Role |
| --- | --- |
| `src/PayrollAgent.Domain` | Entities and the payroll engine (PF, ESI, PT, TDS, gratuity). No dependencies. |
| `src/PayrollAgent.Application` | Use cases, validation, interfaces for data access |
| `src/PayrollAgent.Infrastructure` | EF Core + SQL Server, Identity, JWT, migrations |
| `src/PayrollAgent.Api` | Minimal API endpoints, error handling, OpenAPI + Swagger UI + Scalar |
| `tests/PayrollAgent.Domain.Tests` | Payroll rules against hand-worked payslips |
| `tests/PayrollAgent.Api.Tests` | End-to-end API tests against SQL Server |

## Tests

```powershell
dotnet test
```

Each API test class creates and drops its own `PayrollAgentDb_Test_<id>` database on localhost with Windows
authentication. Set `PAYROLL_TEST_DB` to use another server.

## Branches

Never commit to `main`. Each change goes on its own `cc/<topic>` branch and
is merged through a pull request after review.
