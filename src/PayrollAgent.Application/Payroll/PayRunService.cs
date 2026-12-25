using FluentValidation;
using Microsoft.EntityFrameworkCore;
using PayrollAgent.Application.Abstractions;
using PayrollAgent.Application.Businesses;
using PayrollAgent.Application.Common;
using PayrollAgent.Domain;
using PayrollAgent.Domain.Entities;
using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Application.Payroll;

/// <summary>
/// Monthly pay runs: Draft → Approved → Locked. Months are approved in order, because the tax for a month is
/// built on the ones before it. Every change runs in one serializable transaction, so that rule still holds
/// when two requests arrive together, and repeating a request that has already worked changes nothing.
/// </summary>
public sealed class PayRunService(IAppDbContext db, BusinessService businesses, ICurrentUser user, TimeProvider clock)
{
    /// <summary>Every pay run, newest first.</summary>
    public async Task<IReadOnlyList<PayRunSummary>> ListAsync(CancellationToken ct)
    {
        var businessId = await businesses.RequireBusinessIdAsync(ct);
        return await db.PayRuns.Where(r => r.BusinessId == businessId)
            .OrderByDescending(r => r.Year).ThenByDescending(r => r.Month)
            .Select(r => r.Status == PayRunStatus.Draft
                ? new PayRunSummary(r.Year, r.Month, r.Status, null, null, null, null, null, null)
                : new PayRunSummary(r.Year, r.Month, r.Status, r.ApprovedAt, r.LockedAt, r.Lines.Count,
                    r.Lines.Sum(l => l.Payslip.Gross), r.Lines.Sum(l => l.Payslip.NetPay), r.Lines.Sum(l => l.Payslip.EmployerCost)))
            .ToListAsync(ct);
    }

    /// <summary>One pay run with its payslips: saved ones if it is approved, worked out now if it is a draft.</summary>
    public async Task<PayRunResponse> GetAsync(PayMonth month, CancellationToken ct) =>
        await ToResponseAsync(await LoadAsync(month, ct), ct);

    /// <summary>Creates the month's draft, or replaces the unpaid-leave days of the one that is there.</summary>
    public async Task<PayRunResponse> SaveDraftAsync(PayMonth month, PayRunDraftRequest request, CancellationToken ct)
    {
        const int fy = StatutoryRules.FinancialYear;
        if (month.Month is < 1 or > 12 || PayslipCalculator.FinancialYearStart(month.Year, month.Month) != fy)
            throw new ValidationException([new("Month", $"Payroll rules are set up for April {fy} to March {fy + 1} only.")]);
        var lop = request.LopDays ?? new Dictionary<Guid, decimal>();
        if (lop.Values.Any(v => v < 0 || v > 31 || v % 0.5m != 0))
            throw new ValidationException([new("LopDays", "Loss-of-pay days must be between 0 and 31, in steps of 0.5.")]);

        return await db.InTransactionAsync(async () =>
        {
            var run = await FindAsync(month, ct);
            if (run is null)
            {
                run = new() { BusinessId = await businesses.RequireBusinessIdAsync(ct), Year = month.Year, Month = month.Month };
                db.PayRuns.Add(run);
            }
            RequireDraft(run);
            await RequireNoLaterApprovedAsync(run, ct);

            var employed = (await db.ListEmployeesAsync(run.BusinessId, ct)).Where(e => e.EmployedDuring(run.Year, run.Month)).Select(e => e.Id);
            var unknown = lop.Keys.Except(employed).ToList();
            if (unknown.Count > 0) throw new NotFoundException($"Not on the books this month: {string.Join(", ", unknown)}.");

            run.LopDays = new(lop);
            await db.SaveChangesAsync(ct);
            return await ToResponseAsync(run, ct);
        }, ct);
    }

    /// <summary>Deletes a draft. Does nothing if the month has no pay run.</summary>
    public Task DeleteDraftAsync(PayMonth month, CancellationToken ct) => db.InTransactionAsync(async () =>
    {
        if (await FindAsync(month, ct) is not { } run) return 0;
        RequireDraft(run);
        db.PayRuns.Remove(run);
        return await db.SaveChangesAsync(ct);
    }, ct);

    /// <summary>Saves the payslips, unless something is blocking them or the total is not the one that was reviewed.</summary>
    public Task<PayRunResponse> ApproveAsync(PayMonth month, ApprovePayRunRequest request, CancellationToken ct) => db.InTransactionAsync(async () =>
    {
        var run = await LoadAsync(month, ct);
        if (run.Status != PayRunStatus.Draft) return await ToResponseAsync(run, ct);

        var earlierDraft = await db.PayRuns.Where(r => r.BusinessId == run.BusinessId && r.Status == PayRunStatus.Draft
                && (r.Year < run.Year || (r.Year == run.Year && r.Month < run.Month)))
            .Select(r => new { r.Year, r.Month }).FirstOrDefaultAsync(ct);
        if (earlierDraft is not null)
            throw new ConflictException($"Approve or delete the {earlierDraft.Year}-{earlierDraft.Month:00} draft first.");

        var (lines, blockers) = await CalculateAsync(run, ct);
        var draft = PayRunResponse.From(run, lines, blockers, []);
        if (draft.Blockers.Count > 0) throw new ConflictException($"Fix these first: {string.Join(" ", draft.Blockers)}");
        if (draft.Totals.NetPay != request.NetPay)
            throw new ConflictException($"Net pay is now {draft.Totals.NetPay}, not {request.NetPay}. Review the pay run again.");

        run.Lines.AddRange(lines);
        run.Status = PayRunStatus.Approved;
        run.ApprovedAt = clock.GetUtcNow();
        run.ApprovedByUserId = user.UserId;
        await db.SaveChangesAsync(ct);
        return await ToResponseAsync(run, ct);
    }, ct);

    /// <summary>Turns an approved pay run back into a draft and removes its saved payslips.</summary>
    public Task<PayRunResponse> ReopenAsync(PayMonth month, CancellationToken ct) => db.InTransactionAsync(async () =>
    {
        var run = await LoadAsync(month, ct);
        if (run.Status == PayRunStatus.Locked) throw new ConflictException("This pay run is locked, so it can't be changed.");
        if (run.Status == PayRunStatus.Approved)
        {
            await RequireNoLaterApprovedAsync(run, ct);
            run.Lines.Clear();
            run.Status = PayRunStatus.Draft;
            run.ApprovedAt = null;
            run.ApprovedByUserId = null;
            await db.SaveChangesAsync(ct);
        }
        return await ToResponseAsync(run, ct);
    }, ct);

    /// <summary>Marks an approved pay run as paid. This can't be undone.</summary>
    public Task<PayRunResponse> LockAsync(PayMonth month, CancellationToken ct) => db.InTransactionAsync(async () =>
    {
        var run = await LoadAsync(month, ct);
        if (run.Status == PayRunStatus.Draft) throw new ConflictException("Approve this pay run before locking it.");
        if (run.Status == PayRunStatus.Approved)
        {
            run.Status = PayRunStatus.Locked;
            run.LockedAt = clock.GetUtcNow();
            run.LockedByUserId = user.UserId;
            await db.SaveChangesAsync(ct);
        }
        return await ToResponseAsync(run, ct);
    }, ct);

    /// <summary>The month's pay run with its saved payslips, or null.</summary>
    private async Task<PayRun?> FindAsync(PayMonth month, CancellationToken ct)
    {
        var businessId = await businesses.RequireBusinessIdAsync(ct);
        return await db.PayRuns.Include(r => r.Lines.OrderBy(l => l.EmployeeCode))
            .SingleOrDefaultAsync(r => r.BusinessId == businessId && r.Year == month.Year && r.Month == month.Month, ct);
    }

    /// <summary>The month's pay run with its saved payslips. Throws if there is none.</summary>
    private async Task<PayRun> LoadAsync(PayMonth month, CancellationToken ct) =>
        await FindAsync(month, ct) ?? throw new NotFoundException($"There is no pay run for {month.Year}-{month.Month:00}.");

    /// <summary>Throws if the pay run is approved or locked.</summary>
    private static void RequireDraft(PayRun run)
    {
        if (run.Status != PayRunStatus.Draft)
            throw new ConflictException($"This pay run is {run.Status.ToString().ToLowerInvariant()}, so it can't be changed.");
    }

    /// <summary>Throws if a later month is approved or locked, because its tax was built on this one.</summary>
    private async Task RequireNoLaterApprovedAsync(PayRun run, CancellationToken ct)
    {
        if (await db.PayRuns.AnyAsync(r => r.BusinessId == run.BusinessId && r.Status != PayRunStatus.Draft
                && (r.Year > run.Year || (r.Year == run.Year && r.Month > run.Month)), ct))
            throw new ConflictException("A later month is already approved, and its tax was built on this one.");
    }

    /// <summary>The pay run as the API returns it. A draft's payslips are worked out first.</summary>
    private async Task<PayRunResponse> ToResponseAsync(PayRun run, CancellationToken ct)
    {
        var (lines, blockers) = run.Status == PayRunStatus.Draft ? await CalculateAsync(run, ct) : (run.Lines, []);
        var saved = (await LoadEarlierAsync(run, ct)).Select(r => r.Month).ToHashSet();
        var estimated = EarlierMonths(run).Where(m => !saved.Contains(m.Month))
            .Select(m => new DateOnly(m.Year, m.Month, 1).ToString("MMM yyyy", System.Globalization.CultureInfo.InvariantCulture)).ToList();
        return PayRunResponse.From(run, lines, blockers, estimated.Count == 0 ? [] :
            [$"No approved pay run for {string.Join(", ", estimated)}, so any pay and tax in those months is estimated, assuming no unpaid leave."]);
    }

    /// <summary>Works out a payslip for everyone employed in the month, and lists what stops the pay run as a whole.</summary>
    private async Task<(List<PayRunLine> Lines, List<string> Blockers)> CalculateAsync(PayRun run, CancellationToken ct)
    {
        var employees = (await db.ListEmployeesAsync(run.BusinessId, ct)).Where(e => e.EmployedDuring(run.Year, run.Month)).ToList();
        var earlier = (await LoadEarlierAsync(run, ct)).ToDictionary(r => r.Month, r => r.Lines.ToDictionary(l => l.EmployeeId, l => l.Payslip));
        var lines = new List<PayRunLine>();
        var blockers = new List<string>();
        if (employees.Count == 0) blockers.Add("No one was employed this month.");
        foreach (var e in employees)
        {
            var lop = run.LopDays.GetValueOrDefault(e.Id);
            if (CalculatePayslip(e, run, lop, earlier) is { } payslip)
                lines.Add(new() { EmployeeId = e.Id, EmployeeCode = e.EmployeeCode, EmployeeName = e.FullName, LopDays = lop, Payslip = payslip });
            else
                blockers.Add($"{e.FullName}: no salary structure in force this month.");
        }
        return (lines, blockers);
    }

    /// <summary>The approved and locked pay runs before this one in the same financial year, with their payslips.</summary>
    private Task<List<PayRun>> LoadEarlierAsync(PayRun run, CancellationToken ct)
    {
        var fyStart = PayslipCalculator.FinancialYearStart(run.Year, run.Month);
        return db.PayRuns.AsNoTracking().Include(r => r.Lines)
            .Where(r => r.BusinessId == run.BusinessId && r.Status != PayRunStatus.Draft
                && (r.Year > fyStart || (r.Year == fyStart && r.Month >= 4))
                && (r.Year < run.Year || (r.Year == run.Year && r.Month < run.Month)))
            .ToListAsync(ct);
    }

    /// <summary>The months of the financial year before this pay run, oldest first.</summary>
    private static IEnumerable<PayMonth> EarlierMonths(PayRun run)
    {
        var april = new DateOnly(PayslipCalculator.FinancialYearStart(run.Year, run.Month), 4, 1);
        return Enumerable.Range(0, PayslipCalculator.FinancialYearMonthIndex(run.Month) - 1)
            .Select(april.AddMonths).Select(d => new PayMonth(d.Year, d.Month));
    }

    /// <summary>
    /// One employee's payslip, or null if they have no salary in the month. Pay, tax and ESI cover so far this
    /// year come from the saved payslips. A month with no saved pay run is estimated, assuming no unpaid leave.
    /// </summary>
    /// <param name="earlier">Saved payslips by month, then employee.</param>
    private static Payslip? CalculatePayslip(Employee e, PayRun run, decimal lopDays, Dictionary<int, Dictionary<Guid, Payslip>> earlier)
    {
        decimal ytdGross = 0, ytdTds = 0;
        var esiCovered = false;
        foreach (var m in EarlierMonths(run))
        {
            if (m.Month == StatutoryRules.EsiPeriodStartMonth(m.Month)) esiCovered = false;
            var slip = earlier.TryGetValue(m.Month, out var saved) ? saved.GetValueOrDefault(e.Id)
                : e.EmployedDuring(m.Year, m.Month) ? Calculate(m, 0) : null;
            if (slip is null) continue;
            ytdGross += slip.Gross;
            ytdTds += slip.Deductions.Tds;
            esiCovered |= slip.EsiCovered;
        }
        if (run.Month == StatutoryRules.EsiPeriodStartMonth(run.Month)) esiCovered = false;
        return Calculate(new(run.Year, run.Month), lopDays);

        Payslip? Calculate(PayMonth m, decimal lop)
        {
            var start = new DateOnly(m.Year, m.Month, 1);
            var end = start.AddMonths(1).AddDays(-1);
            var salaries = e.SalariesDuring(start, e.DateOfExit < end ? e.DateOfExit.Value : end);
            return salaries.Count == 0 ? null : PayslipCalculator.Calculate(new PayslipInput(
                m.Year, m.Month,
                new PayslipEmployee(e.DateOfBirth, e.DateOfJoining, e.DateOfExit, e.Gender, e.WorkState, e.TaxRegime, e.PfOptedOut, e.Pan is not null),
                salaries.Select(s => new SalaryPeriod(s.EffectiveFrom, s.Components)).ToList(),
                salaries[^1].RestrictPfToCeiling, lop, esiCovered, ytdGross, ytdTds));
        }
    }
}
