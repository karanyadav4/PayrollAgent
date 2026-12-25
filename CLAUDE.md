# Working on PayrollAgent

Setup, project layout and test commands are in README.md. Scope and statutory rules are in docs/MVP-SPEC.md.

## Merging

- Review the full diff before proposing a merge: correctness first, then duplication, then tests.
- Never push to or merge into `main` without the owner's explicit yes for that specific change.
- `dotnet build` and `dotnet test` must pass, API tests included. Say so if they could not be run.

## Writing code

Before adding code, stop at the first of these that works:

1. Don't build it, if nothing needs it yet.
2. Reuse what is already in this repo. Search first.
3. Use .NET, EF Core, FluentValidation or an installed package.
4. Write the smallest version that is correct.

Never cut validation, security, error handling or payroll accuracy to save lines.

- Shared MSBuild settings go in `Directory.Build.props`, not in each `.csproj`.
- Statutory rates and limits go in `StatutoryRules.cs`, with a source for any change.
- "Today" is the date in India: use `clock.TodayInIndia()`.
- A text field needs the same maximum length in its validator and in `AppDbContext`.

- Give every method in `src` a one-line `///` summary: what it is for, or why, rather than its name again.
- New endpoints go in the `/api/v1` group, which adds sign-in and the rate limit.
- Database calls are retried after temporary failures, so an explicit transaction must run inside
  `Database.CreateExecutionStrategy()`. Prefer a single `SaveChanges`, which is already one transaction.

## Tests

- Fix a bug by first writing a test that fails because of it.
- Work expected rupee amounts out by hand and show the working in a comment.
- Test payroll rules in Domain.Tests. Use Api.Tests for what needs HTTP or the database.
- Don't add tests that repeat a case already covered.
