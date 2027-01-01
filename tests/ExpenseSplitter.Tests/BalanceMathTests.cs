using ExpenseSplitter.Core.Entities;
using ExpenseSplitter.Core.Enums;
using ExpenseSplitter.Core.Services;

namespace ExpenseSplitter.Tests;

public class BalanceMathTests
{
    // Random groups with every mix of payer and split. The seed is fixed so a failure can be repeated.
    [Fact]
    public void RandomGroups_MoneyAlwaysAddsUpAndSettlementsClearEverything()
    {
        var random = new Random(12345);
        for (int round = 0; round < 2000; round++)
        {
            var members = Enumerable.Range(1, random.Next(1, 9)).ToList();
            var expenses = Enumerable.Range(0, random.Next(1, 8)).Select(_ => RandomExpense(random, members)).ToList();

            Assert.All(expenses, e => Assert.Equal(e.Amount, e.Shares.Sum(s => s.AmountOwed)));

            var balances = BalanceCalculator.Calculate(members, expenses, Array.Empty<Settlement>());
            Assert.Equal(0, balances.Values.Sum());

            var payments = DebtSimplifier.Simplify(balances);
            Assert.True(payments.Count < Math.Max(members.Count, 1) || payments.Count == 0);
            Assert.All(payments, p => Assert.True(p.Amount > 0 && p.FromUserId != p.ToUserId));

            var settlements = payments.Select(p => new Settlement { FromUserId = p.FromUserId, ToUserId = p.ToUserId, Amount = p.Amount });
            Assert.All(BalanceCalculator.Calculate(members, expenses, settlements).Values, b => Assert.Equal(0, b));
        }
    }

    [Fact]
    public async Task Simplify_BalancesThatDoNotCancelOut_StillFinishes()
    {
        var work = Task.Run(() => DebtSimplifier.Simplify(new Dictionary<int, decimal> { [1] = 5.01m, [2] = -5m }));

        Assert.Same(work, await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(5))));
        Assert.Equal(5m, Assert.Single(await work).Amount);
    }

    private static Expense RandomExpense(Random random, List<int> members)
    {
        decimal amount = random.Next(1, 1_000_000) / 100m;
        var people = members.Where(_ => random.Next(4) > 0).DefaultIfEmpty(members[0]).ToList();
        var splitType = (SplitType)random.Next(3);
        var values = splitType switch
        {
            SplitType.Exact => RandomParts(random, amount, people.Count),
            SplitType.Percentage => RandomParts(random, 100, people.Count),
            _ => people.Select(_ => 0m).ToList()
        };
        var expense = new Expense
        {
            Amount = amount,
            SplitType = splitType,
            Shares = SplitCalculator.CalculateShares(amount, splitType,
                people.Select((id, i) => new SplitRequest { UserId = id, Value = values[i] }).ToList())
        };

        int payerKind = random.Next(3);
        if (payerKind == 0)
            expense.PaidByUserId = members[random.Next(members.Count)];
        else if (payerKind == 1)
            expense.Payments = RandomParts(random, amount, members.Count)
                .Select((part, i) => new ExpensePayment { UserId = members[i], Amount = part }).ToList();
        return expense;
    }

    private static List<decimal> RandomParts(Random random, decimal total, int count)
    {
        var parts = new List<decimal>();
        for (int i = 1; i < count; i++)
        {
            decimal part = random.Next(0, (int)(total * 100) + 1) / 100m;
            parts.Add(part);
            total -= part;
        }
        parts.Add(total);
        return parts;
    }
}
