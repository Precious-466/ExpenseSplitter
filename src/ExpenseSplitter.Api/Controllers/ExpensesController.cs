using ExpenseSplitter.Core.DTOs;
using ExpenseSplitter.Core.Entities;
using ExpenseSplitter.Core.Services;
using ExpenseSplitter.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Controllers;

[Route("api/groups/{groupId}/[controller]")]
public class ExpensesController : ApiControllerBase
{
    private readonly AppDbContext _db;

    public ExpensesController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<ActionResult<List<ExpenseDto>>> GetExpenses(int groupId)
    {
        if (!await IsMember(groupId)) return Forbid();

        var expenses = await _db.Expenses
            .Where(e => e.GroupId == groupId)
            .Include(e => e.PaidBy)
            .Include(e => e.Payments).ThenInclude(p => p.User)
            .Include(e => e.Shares).ThenInclude(s => s.User)
            .AsSplitQuery()
            .OrderByDescending(e => e.IncurredAt)
            .ToListAsync();

        return Ok(expenses.Select(ToDto).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<ExpenseDto>> CreateExpense(int groupId, SaveExpenseRequest request)
    {
        var expense = new Expense { GroupId = groupId };
        _db.Expenses.Add(expense);
        return await SaveExpense(expense, request);
    }

    [HttpPut("{expenseId}")]
    public async Task<ActionResult<ExpenseDto>> UpdateExpense(int groupId, int expenseId, SaveExpenseRequest request)
    {
        if (!await IsMember(groupId)) return Forbid();

        var expense = await _db.Expenses
            .Include(e => e.Payments)
            .Include(e => e.Shares)
            .AsSplitQuery()
            .FirstOrDefaultAsync(e => e.Id == expenseId && e.GroupId == groupId);
        if (expense is null) return NotFound();

        return await SaveExpense(expense, request);
    }

    // Shared by create and update so both follow the same rules.
    private async Task<ActionResult<ExpenseDto>> SaveExpense(Expense expense, SaveExpenseRequest request)
    {
        var members = await _db.GroupMembers
            .Where(m => m.GroupId == expense.GroupId)
            .Include(m => m.User)
            .ToDictionaryAsync(m => m.UserId, m => m.User);
        if (members.Count == 0) return NotFound();
        if (!members.ContainsKey(CurrentUserId)) return Forbid();

        if (request.Amount <= 0) return BadRequest("Amount must be positive.");
        if (!IsWholeCents(request.Amount)
            || request.Participants.Any(p => !IsWholeCents(p.Value ?? 0))
            || (request.Payments ?? new List<ExpensePaymentRequest>()).Any(p => !IsWholeCents(p.Amount)))
            return BadRequest("Amounts can have at most 2 decimal places.");
        if (string.IsNullOrWhiteSpace(request.Description)) return BadRequest("Description is required.");
        if (request.PaidByUserId is int payerId && !members.ContainsKey(payerId))
            return BadRequest("Payer must be a member of the group.");
        if (request.Participants.Any(p => !members.ContainsKey(p.UserId)))
            return BadRequest("All participants must be members of the group.");
        if (request.Participants.DistinctBy(p => p.UserId).Count() != request.Participants.Count)
            return BadRequest("Each participant can only be listed once.");
        if (request.Participants.Any(p => p.Value < 0))
            return BadRequest("Split values can't be negative.");

        var payments = (request.Payments ?? new List<ExpensePaymentRequest>()).Where(p => p.Amount != 0).ToList();
        if (payments.Count > 0)
        {
            if (request.PaidByUserId is not null)
                return BadRequest("Choose either one payer or several, not both.");
            if (payments.Any(p => p.Amount < 0))
                return BadRequest("Paid amounts can't be negative.");
            if (payments.Any(p => !members.ContainsKey(p.UserId)))
                return BadRequest("Everyone who paid must be a member of the group.");
            if (payments.DistinctBy(p => p.UserId).Count() != payments.Count)
                return BadRequest("Each person who paid can only be listed once.");
            if (payments.Sum(p => p.Amount) != request.Amount)
                return BadRequest($"Paid amounts ({payments.Sum(p => p.Amount)}) must add up to the expense total ({request.Amount}).");
        }

        List<ExpenseShare> shares;
        try
        {
            var splitRequests = request.Participants
                .Select(p => new SplitRequest { UserId = p.UserId, Value = p.Value })
                .ToList();
            shares = SplitCalculator.CalculateShares(request.Amount, request.SplitType, splitRequests);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }

        expense.Description = request.Description.Trim();
        expense.Amount = request.Amount;
        expense.Category = request.Category;
        expense.SplitType = request.SplitType;
        expense.PaidByUserId = request.PaidByUserId;
        expense.PaidBy = request.PaidByUserId is int id ? members[id] : null;
        expense.IncurredAt = request.IncurredAt ?? expense.IncurredAt; // Keeps the original date when editing.

        expense.Payments.Clear();
        foreach (var payment in payments)
            expense.Payments.Add(new ExpensePayment { User = members[payment.UserId], UserId = payment.UserId, Amount = payment.Amount });

        expense.Shares.Clear();
        foreach (var share in shares)
        {
            share.User = members[share.UserId];
            expense.Shares.Add(share);
        }

        await _db.SaveChangesAsync();
        return Ok(ToDto(expense));
    }

    [HttpDelete("{expenseId}")]
    public async Task<IActionResult> DeleteExpense(int groupId, int expenseId)
    {
        if (!await IsMember(groupId)) return Forbid();

        var expense = await _db.Expenses.FirstOrDefaultAsync(e => e.Id == expenseId && e.GroupId == groupId);
        if (expense is null) return NotFound();

        _db.Expenses.Remove(expense);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("~/api/groups/{groupId}/analytics/by-category")]
    public async Task<ActionResult<List<CategoryBreakdownDto>>> GetCategoryBreakdown(int groupId)
    {
        if (!await IsMember(groupId)) return Forbid();

        var expenses = await _db.Expenses.Where(e => e.GroupId == groupId).ToListAsync();

        var breakdown = expenses
            .GroupBy(e => e.Category)
            .Select(g => new CategoryBreakdownDto(g.Key.ToString(), g.Sum(e => e.Amount)))
            .ToList();

        return Ok(breakdown);
    }

    [HttpGet("~/api/groups/{groupId}/analytics/monthly")]
    public async Task<ActionResult<List<MonthlyTrendDto>>> GetMonthlyTrend(int groupId)
    {
        if (!await IsMember(groupId)) return Forbid();

        var expenses = await _db.Expenses.Where(e => e.GroupId == groupId).ToListAsync();

        var trend = expenses
            .GroupBy(e => new { e.IncurredAt.Year, e.IncurredAt.Month })
            .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
            .Select(g => new MonthlyTrendDto($"{g.Key.Year}-{g.Key.Month:D2}", g.Sum(e => e.Amount)))
            .ToList();

        return Ok(trend);
    }

    private async Task<bool> IsMember(int groupId) =>
        await _db.GroupMembers.AnyAsync(m => m.GroupId == groupId && m.UserId == CurrentUserId);

    private static ExpenseDto ToDto(Expense e) => new(
        e.Id,
        e.Description,
        e.Amount,
        e.Category,
        e.SplitType,
        e.PaidByUserId,
        e.PaidBy?.Name,
        e.IncurredAt,
        e.Shares.Select(s => new ExpenseShareDto(s.UserId, s.User.Name, s.AmountOwed, s.IsSettled)).ToList(),
        e.Payments.Select(p => new ExpensePaymentDto(p.UserId, p.User.Name, p.Amount)).ToList());
}
