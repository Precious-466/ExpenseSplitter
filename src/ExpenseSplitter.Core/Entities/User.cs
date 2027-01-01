namespace ExpenseSplitter.Core.Entities;

public class User
{
    public int Id { get; set; }
    public string Name { get; set; } = default!;

    // Both are null for a guest: someone added to a group by name who has no account and can't log in.
    public string? Email { get; set; }
    public string? PasswordHash { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<GroupMember> GroupMemberships { get; set; } = new List<GroupMember>();
    public ICollection<Expense> ExpensesPaid { get; set; } = new List<Expense>();
}
