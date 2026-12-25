# Design: saved pay runs and a sturdier API

_Status: approved and built, December 2026, in two pull requests: PR A, then PR B._

## Why

Before this, a pay run was only a preview. Nothing was stored, so:

- Tax for each month was worked out from **estimates** of the earlier months, assuming no unpaid leave.
- Editing an employee could change the answer for a month that was already paid.
- Payslips, bank files and PF/ESI returns had nothing fixed to be built from.

## Delivery: two pull requests

| | Contents | Why separate |
| --- | --- | --- |
| **PR A: platform** | `/api/v1`, rate limits, database retries, token refresh in one save, a comment on every method | Touches many files but changes no payroll numbers |
| **PR B: pay runs** | Tables, workflow, endpoints, tax from saved figures | Payroll logic, so it needs the closest review |

---

## PR A: platform

### Versioning

Every route moves from `/api/...` to `/api/v1/...` through the one route group in `Program.cs`.

- **Why in the URL:** easy to see, test in a browser and find in logs. A version header is tidier in theory but easy to forget.
- **Why no versioning package:** there is one version. Add `Asp.Versioning` when a v2 exists.
- The old `/api/...` routes stop working. There is no UI yet, so nothing else depends on them.

### Rate limiting

Uses the limiter built into ASP.NET Core. Over the limit returns `429` with a `Retry-After` header.

| Policy | Applies to | Limit | Counted per |
| --- | --- | --- | --- |
| `auth` | register, login, refresh, logout | 10 a minute | IP address |
| default | everything else | 100 a minute | signed-in user |

- Account lockout (already built) protects one account. The IP limit slows someone trying many accounts.
- Limits are settings, so tests and production can differ.
- **Known limits:** counts are held in memory, so each server has its own. Behind a reverse proxy, forwarded headers must be configured or every user shares the proxy's IP.

### Retries

EF Core's `EnableRetryOnFailure` retries short-lived SQL Server failures such as dropped connections and deadlocks.

- It does **not** retry real errors such as a duplicate employee code.
- Our code makes no calls to outside services, so a retry library such as Polly has nothing to do yet. Add it with the first bank or email integration.
- A retry is only safe if running the work twice does no harm. That is what transactions and idempotency are for.

### Token refresh in one save

Refreshing a login saves the new token, then revokes the old one in a second save. A crash between them leaves both valid. Both changes move into one `SaveChanges`, which is one transaction.

### Comments

Every method in `src` gets a one-line `///` summary, and `CLAUDE.md` gets the rule. Comments say what the method is for or why, not a repeat of its name. Test methods are left out because their names are already sentences.

---

## PR B: pay runs

### Workflow

```
          approve            lock
 Draft ------------> Approved ------> Locked
   ^                    |
   +------ reopen ------+
```

| Status | Meaning | Numbers |
| --- | --- | --- |
| Draft | Being prepared. Reviewing means looking at the draft. | Worked out each time it is read, so never out of date |
| Approved | Checked by the owner | Saved. Can be reopened. |
| Locked | Paid | Saved for good. Can't be changed or deleted. |

There is no separate "In review" status. The app has one user, who would be sending it to themselves. Add it with invited users.

### Endpoints (under `/api/v1`)

| Call | Does |
| --- | --- |
| `GET /pay-runs` | Lists pay runs with status and totals |
| `GET /pay-runs/2026/12` | One pay run with every payslip |
| `PUT /pay-runs/2026/12` | Creates the draft, or replaces its unpaid-leave days |
| `DELETE /pay-runs/2026/12` | Deletes a draft |
| `POST /pay-runs/2026/12/approve` | Saves the numbers. The body carries the net pay total you reviewed. |
| `POST /pay-runs/2026/12/reopen` | Approved back to Draft; removes the saved numbers |
| `POST /pay-runs/2026/12/lock` | Marks it paid, for good |

`POST /payroll/preview` is removed: a draft does the same job.

### Rules

1. Approve is refused while there are blockers (no salary, unsupported tax regime, unconfigured state).
2. Approve is refused if the total differs from the one sent, because something changed since the review.
3. Months go in order. A month can't be approved while an earlier one is a draft, and can't be created or reopened once a later one is approved, because later tax was built on it.
4. A salary change dated inside an approved or locked month is refused. Otherwise it would look applied but never be paid.
   So is a joining or exit date that changes the days worked in such a month, because its payslips would then be wrong.
5. Year-to-date pay, tax and ESI cover come from saved pay runs. A month with no saved run is still estimated, and the pay run says so in its notes.

### Data

**PayRuns:** id, business, year, month, status, unpaid-leave days, and who approved and locked it and when.
Unique on (business, year, month).

**PayRunLines:** one row per employee, written on approval. Employee id, plus copies of the code and name, and every figure on the payslip in its own `decimal(12,2)` column.
Unique on (pay run, employee). An employee with saved lines can't be deleted.

- **Why copy the name and figures:** a payslip is a record of what was paid. It must not change when the employee does.
- **Why columns, not one JSON blob:** PF, ESI and TDS returns need to add these figures up in SQL.
- The engine's existing `Payslip` records are mapped to the columns, so there is no second set of classes.

### Transactions

Approve, reopen, lock and draft changes each run in one **serializable** transaction, through one shared helper.

- **Why explicit:** one `SaveChanges` is already all-or-nothing. But rule 3 reads *other* months before writing this one. Without isolation, reopening November while approving December could let both succeed.
- **Why not everywhere:** serializable holds more locks. These actions happen a few times a month, so the cost doesn't matter here.
- The helper runs inside EF Core's retry strategy and clears tracked changes before each attempt, so a deadlock is retried from a clean start.

### Idempotency

Sending the same request twice must have the same effect as sending it once.

| Request | Why a repeat is safe |
| --- | --- |
| `PUT` a pay run | The month is the identity, and the database allows one per month |
| approve, reopen, lock | If it is already in that status, the current pay run is returned |
| Add a salary revision | Same date replaces the same row (already true) |
| Add an employee | Employee code is unique, so a repeat returns `409`, never a duplicate (already true) |

**No `Idempotency-Key` header yet.** It needs a table of keys, stored responses, expiry and clean-up. It is the right tool when an action has no natural identity, such as sending a bank payment. Every action here has one, so the database already gives the guarantee. Add the header with bank payments.

### Tests

- Workflow: each allowed step, and each refused one.
- Tax in December uses November's saved unpaid leave, checked against a hand-worked amount.
- Changing an employee after approval leaves the saved payslip unchanged.
- Repeating approve and lock changes nothing.
- Two approvals at the same moment save one set of lines.
- A temporary database failure is retried and succeeds.
- Going over a rate limit returns `429`.

## Not included

Payslip PDFs, bank files, statutory returns, arrears and corrections to locked months, and more than one user. A mistake in a locked month has no fix inside the app until arrears are built.

## Decisions made

1. **No opening balances.** This is a practice project, so months without a saved pay run are estimated.
   Real use would need each employee's pay and tax so far this year.
2. **No `Idempotency-Key` header for now**, for the reasons above.
