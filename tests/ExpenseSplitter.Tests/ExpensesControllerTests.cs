using System.Security.Claims;
using System.Text.Json;
using ExpenseSplitter.Api.Controllers;
using ExpenseSplitter.Core.DTOs;
using ExpenseSplitter.Core.Entities;
using ExpenseSplitter.Core.Enums;
using ExpenseSplitter.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Tests;

public class ExpensesControllerTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly AppDbContext _db;
    private readonly User _ann = new() { Name = "ann", Email = "ann@example.com", PasswordHash = "not-used" };
    private readonly User _outsider = new() { Name = "out", Email = "out@example.com", PasswordHash = "not-used" };
    private readonly User _sita = new() { Name = "Sita" };
    private readonly User _hari = new() { Name = "Hari" };
    private readonly Group _group;

    public ExpensesControllerTests()
    {
        _connection.Open();
        _db = NewDb();
        _db.Database.EnsureCreated();
        _group = new Group { Name = "Trip", CreatedBy = _ann };
        foreach (var user in new[] { _ann, _sita, _hari })
            _group.Members.Add(new GroupMember { User = user });
        _db.AddRange(_group, _outsider);
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task EveryonePaidOwnShare_NobodyOwesAnything()
    {
        await Create(Request(1000, paidBy: null));

        var balances = await GetBalances();
        Assert.All(balances.Balances, b => Assert.Equal(0, b.NetBalance));
        Assert.Empty(balances.SuggestedSettlements);
        Assert.Equal(0, await GetDashboardBalance());
    }

    [Fact]
    public async Task OnePersonPaid_OthersOweTheirShare()
    {
        await Create(Request(900, paidBy: _ann.Id));

        var balances = (await GetBalances()).Balances.ToDictionary(b => b.UserName, b => b.NetBalance);
        Assert.Equal(600, balances["ann"]);
        Assert.Equal(-300, balances["Sita"]);
        Assert.Equal(-300, balances["Hari"]);
    }

    [Fact]
    public async Task PeoplePaidDifferentAmounts_BalancesComparePaidWithShare()
    {
        var created = await Create(Request(3000, paidBy: null) with { Payments = Paid(899, 401, 1700) });

        var result = await GetBalances();
        var balances = result.Balances.ToDictionary(b => b.UserName, b => b.NetBalance);
        Assert.Equal((-101m, -599m, 700m), (balances["ann"], balances["Sita"], balances["Hari"]));
        Assert.All(result.SuggestedSettlements, t => Assert.Equal("Hari", t.ToUserName));
        Assert.Equal(-101, await GetDashboardBalance());

        // Switching back to "everyone paid their own share" must clear the saved payments.
        await Expenses(_ann).UpdateExpense(_group.Id, created.Id, Request(3000, paidBy: null));
        Assert.Empty(_db.ExpensePayments);
        Assert.Empty((await GetBalances()).SuggestedSettlements);
    }

    [Fact]
    public async Task InvalidPayments_AreRejected()
    {
        var valid = Request(100, paidBy: null);
        var requests = new[]
        {
            valid with { Amount = 10.005m },
            valid with { Payments = Paid(50, 20, 20) },
            valid with { Payments = Paid(150, -50, 0) },
            valid with { PaidByUserId = _ann.Id, Payments = Paid(50, 50, 0) },
            valid with { Payments = new List<ExpensePaymentRequest> { new(_outsider.Id, 100) } },
            valid with { Payments = new List<ExpensePaymentRequest> { new(_ann.Id, 50), new(_ann.Id, 50) } }
        };

        foreach (var request in requests)
        {
            using var db = NewDb();
            var result = await As(new ExpensesController(db), _ann).CreateExpense(_group.Id, request);
            Assert.IsType<BadRequestObjectResult>(result.Result);
        }
        Assert.Empty(_db.Expenses);
    }

    [Fact]
    public async Task Update_ReplacesValuesAndSharesAndKeepsDate()
    {
        var created = await Create(Request(1000, paidBy: _ann.Id));
        var request = new SaveExpenseRequest("Lunch", 500, ExpenseCategory.Transport, SplitType.Exact, null, null,
            new List<ExpenseShareRequest> { new(_ann.Id, 200), new(_sita.Id, 300) });

        // A separate context, as in a real request.
        using (var db = NewDb())
            Assert.IsType<OkObjectResult>((await As(new ExpensesController(db), _ann).UpdateExpense(_group.Id, created.Id, request)).Result);

        using var check = NewDb();
        var saved = await check.Expenses.Include(e => e.Shares).SingleAsync();
        Assert.Equal(("Lunch", 500m, ExpenseCategory.Transport, (int?)null),
            (saved.Description, saved.Amount, saved.Category, saved.PaidByUserId));
        Assert.Equal(created.IncurredAt, saved.IncurredAt);
        Assert.Equal(new[] { 200m, 300m }, saved.Shares.Select(s => s.AmountOwed).Order());
        Assert.Equal(2, await check.ExpenseShares.CountAsync());
    }

    [Fact]
    public async Task Update_InvalidValues_ChangesNothing()
    {
        var created = await Create(Request(1000, paidBy: _ann.Id));

        var results = new[]
        {
            await Expenses(_ann).UpdateExpense(_group.Id, created.Id, Request(0, _ann.Id)),
            await Expenses(_ann).UpdateExpense(_group.Id, created.Id, Request(10, _outsider.Id)),
            await Expenses(_ann).UpdateExpense(_group.Id, created.Id, Request(10, null) with
            {
                SplitType = SplitType.Exact,
                Participants = new List<ExpenseShareRequest> { new(_ann.Id, -5), new(_sita.Id, 15) }
            }),
            await Expenses(_ann).UpdateExpense(_group.Id, created.Id, Request(10, null) with
            {
                Participants = new List<ExpenseShareRequest> { new(_ann.Id, null), new(_ann.Id, null) }
            })
        };

        Assert.All(results, r => Assert.IsType<BadRequestObjectResult>(r.Result));
        using var check = NewDb();
        Assert.Equal(1000, (await check.Expenses.SingleAsync()).Amount);
    }

    [Fact]
    public async Task Update_ByOutsiderOrMissingExpense_IsRejected()
    {
        var created = await Create(Request(1000, paidBy: _ann.Id));

        Assert.IsType<ForbidResult>((await Expenses(_outsider).UpdateExpense(_group.Id, created.Id, Request(1, null))).Result);
        Assert.IsType<NotFoundResult>((await Expenses(_ann).UpdateExpense(_group.Id, 999, Request(1, null))).Result);
    }

    [Fact]
    public async Task Settlement_ClearsDashboardBalance()
    {
        await Create(Request(900, paidBy: _sita.Id));
        Assert.Equal(-300, await GetDashboardBalance());

        Assert.IsType<NoContentResult>(await Groups().RecordSettlement(_group.Id, new(_ann.Id, _sita.Id, 300)));

        Assert.Equal(0, await GetDashboardBalance());
    }

    [Fact]
    public async Task Settlement_WithOutsiderOrSelf_IsRejected()
    {
        Assert.IsType<BadRequestObjectResult>(await Groups().RecordSettlement(_group.Id, new(_ann.Id, _outsider.Id, 5)));
        Assert.IsType<BadRequestObjectResult>(await Groups().RecordSettlement(_group.Id, new(_outsider.Id, _ann.Id, 5)));
        Assert.IsType<BadRequestObjectResult>(await Groups().RecordSettlement(_group.Id, new(_ann.Id, _ann.Id, 5)));
        Assert.Empty(_db.Settlements);
    }

    [Fact]
    public void Request_WithoutPayerField_IsRejected()
    {
        const string json = """{"Description":"x","Amount":1,"Category":0,"SplitType":0,"Participants":[]}""";

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SaveExpenseRequest>(json));
    }

    private AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private SaveExpenseRequest Request(decimal amount, int? paidBy) => new(
        "Dinner", amount, ExpenseCategory.Food, SplitType.Equal, paidBy, null,
        new List<ExpenseShareRequest> { new(_ann.Id, null), new(_sita.Id, null), new(_hari.Id, null) });

    private List<ExpensePaymentRequest> Paid(decimal ann, decimal sita, decimal hari) =>
        new() { new(_ann.Id, ann), new(_sita.Id, sita), new(_hari.Id, hari) };

    private async Task<ExpenseDto> Create(SaveExpenseRequest request) =>
        Assert.IsType<ExpenseDto>(Assert.IsType<OkObjectResult>(
            (await Expenses(_ann).CreateExpense(_group.Id, request)).Result).Value);

    private async Task<GroupBalancesDto> GetBalances() =>
        Assert.IsType<GroupBalancesDto>(Assert.IsType<OkObjectResult>((await Groups().GetBalances(_group.Id)).Result).Value);

    private async Task<decimal> GetDashboardBalance() =>
        Assert.Single(Assert.IsType<List<GroupSummaryDto>>(
            Assert.IsType<OkObjectResult>((await Groups().GetMyGroups()).Result).Value)).YourBalance;

    private ExpensesController Expenses(User user) => As(new ExpensesController(_db), user);
    private GroupsController Groups() => As(new GroupsController(_db), _ann);

    private static T As<T>(T controller, User user) where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()) }, "Test"))
            }
        };
        return controller;
    }
}
