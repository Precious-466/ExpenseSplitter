using System.Text.Json.Serialization;
using ExpenseSplitter.Core.Enums;

namespace ExpenseSplitter.Core.DTOs;

public record ExpenseShareRequest(int UserId, decimal? Value);

public record ExpensePaymentRequest(int UserId, decimal Amount);

// PaidByUserId is null when several people paid (see Payments) or everyone paid their own share. It must be sent explicitly,
// so leaving it out by mistake isn't read as "nobody owes anything".
public record SaveExpenseRequest(
    string Description,
    decimal Amount,
    ExpenseCategory Category,
    SplitType SplitType,
    [property: JsonRequired] int? PaidByUserId,
    DateTime? IncurredAt,
    List<ExpenseShareRequest> Participants,
    List<ExpensePaymentRequest>? Payments = null);

public record ExpenseShareDto(int UserId, string UserName, decimal AmountOwed, bool IsSettled);

public record ExpensePaymentDto(int UserId, string UserName, decimal Amount);

public record ExpenseDto(
    int Id,
    string Description,
    decimal Amount,
    ExpenseCategory Category,
    SplitType SplitType,
    int? PaidByUserId,
    string? PaidByName,
    DateTime IncurredAt,
    List<ExpenseShareDto> Shares,
    List<ExpensePaymentDto> Payments);
