namespace ExpenseSplitter.Core.Entities;

/// <summary>How much one person put in, for expenses that several people paid towards.</summary>
public class ExpensePayment
{
    public int Id { get; set; }
    public int ExpenseId { get; set; }
    public int UserId { get; set; }
    public decimal Amount { get; set; }

    public Expense Expense { get; set; } = default!;
    public User User { get; set; } = default!;
}
