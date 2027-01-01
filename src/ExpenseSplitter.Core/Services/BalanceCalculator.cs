using ExpenseSplitter.Core.Entities;

namespace ExpenseSplitter.Core.Services;

public static class BalanceCalculator
{
    /// <summary>Positive means the person gets money back, negative means they owe money.</summary>
    public static Dictionary<int, decimal> Calculate(
        IEnumerable<int> memberIds, IEnumerable<Expense> expenses, IEnumerable<Settlement> settlements)
    {
        var balances = memberIds.ToDictionary(id => id, _ => 0m);

        foreach (var expense in expenses)
        {
            if (expense.PaidByUserId is int payerId)
                Add(payerId, expense.Amount);
            else if (expense.Payments.Count > 0)
                foreach (var payment in expense.Payments)
                    Add(payment.UserId, payment.Amount);
            else
                continue; // Everyone already paid their own share, so nobody owes anything.

            foreach (var share in expense.Shares)
                Add(share.UserId, -share.AmountOwed);
        }

        foreach (var settlement in settlements)
        {
            Add(settlement.FromUserId, settlement.Amount);
            Add(settlement.ToUserId, -settlement.Amount);
        }

        return balances;

        void Add(int userId, decimal amount) =>
            balances[userId] = balances.GetValueOrDefault(userId) + amount;
    }
}
