using ExpenseSplitter.Core.DTOs;
using ExpenseSplitter.Core.Entities;
using ExpenseSplitter.Core.Services;
using ExpenseSplitter.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Controllers;

[Route("api/[controller]")]
public class GroupsController : ApiControllerBase
{
    private const int MaxNameLength = 100;

    private readonly AppDbContext _db;

    public GroupsController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<ActionResult<List<GroupSummaryDto>>> GetMyGroups()
    {
        var groups = await _db.Groups
            .Where(g => g.Members.Any(m => m.UserId == CurrentUserId))
            .Include(g => g.Members)
            .Include(g => g.Expenses).ThenInclude(e => e.Shares)
            .Include(g => g.Expenses).ThenInclude(e => e.Payments)
            .AsSplitQuery()
            .ToListAsync();

        var groupIds = groups.Select(g => g.Id).ToList();
        var settlements = (await _db.Settlements.Where(s => groupIds.Contains(s.GroupId)).ToListAsync())
            .ToLookup(s => s.GroupId);

        var result = groups.Select(g =>
        {
            var balances = BalanceCalculator.Calculate(g.Members.Select(m => m.UserId), g.Expenses, settlements[g.Id]);
            return new GroupSummaryDto(g.Id, g.Name, g.Description, g.Members.Count, Math.Round(balances[CurrentUserId], 2));
        }).ToList();

        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<GroupDetailDto>> GetGroup(int id)
    {
        var group = await _db.Groups
            .Include(g => g.Members).ThenInclude(m => m.User)
            .FirstOrDefaultAsync(g => g.Id == id);

        if (group is null) return NotFound();
        if (!group.Members.Any(m => m.UserId == CurrentUserId)) return Forbid();

        var dto = new GroupDetailDto(
            group.Id,
            group.Name,
            group.Description,
            group.Members.Select(m => new GroupMemberDto(m.UserId, m.User.Name, m.User.Email)).ToList());

        return Ok(dto);
    }

    [HttpPost]
    public async Task<ActionResult<GroupDetailDto>> CreateGroup(CreateGroupRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("Group name is required.");

        var emails = request.MemberEmails
            .Select(e => e.Trim().ToLowerInvariant())
            .Where(e => e.Length > 0)
            .Distinct()
            .ToList();
        var users = await _db.Users
            .Where(u => u.Id == CurrentUserId || (u.Email != null && emails.Contains(u.Email)))
            .ToListAsync();

        // Reject unknown emails instead of skipping them, so nobody is left out without the creator noticing.
        var unknownEmails = emails.Except(users.Select(u => u.Email)).ToList();
        if (unknownEmails.Count > 0)
            return BadRequest($"No account found for: {string.Join(", ", unknownEmails)}. Add them by name instead.");

        var takenNames = users.Select(u => u.Name).ToList();
        foreach (var guestName in request.GuestNames ?? new List<string>())
        {
            var error = ValidateGuestName(guestName, takenNames);
            if (error is not null) return BadRequest(error);

            takenNames.Add(guestName.Trim());
            users.Add(new User { Name = guestName.Trim() });
        }

        var group = new Group
        {
            Name = request.Name.Trim(),
            Description = request.Description,
            CreatedByUserId = CurrentUserId
        };
        foreach (var user in users)
            group.Members.Add(new GroupMember { User = user });

        _db.Groups.Add(group);
        await _db.SaveChangesAsync();

        return await GetGroup(group.Id);
    }

    [HttpPost("{id}/members")]
    public async Task<IActionResult> AddMember(int id, AddMemberRequest request)
    {
        var group = await _db.Groups.Include(g => g.Members).ThenInclude(m => m.User).FirstOrDefaultAsync(g => g.Id == id);
        if (group is null) return NotFound();
        if (!group.Members.Any(m => m.UserId == CurrentUserId)) return Forbid();

        if (string.IsNullOrWhiteSpace(request.Email))
            return await AddGuest(group, request.GuestName);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
        if (user is null) return NotFound("No user found with that email.");

        if (group.Members.Any(m => m.UserId == user.Id))
            return Conflict("User is already a member of this group.");

        group.Members.Add(new GroupMember { GroupId = id, UserId = user.Id });
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<IActionResult> AddGuest(Group group, string? name)
    {
        var error = ValidateGuestName(name, group.Members.Select(m => m.User.Name));
        if (error is not null) return BadRequest(error);

        group.Members.Add(new GroupMember { User = new User { Name = name!.Trim() } });
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // Two people with the same name couldn't be told apart on a bill.
    private static string? ValidateGuestName(string? name, IEnumerable<string> takenNames)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return "Name is required.";
        if (trimmed.Length > MaxNameLength) return $"Name can't be longer than {MaxNameLength} characters.";
        if (takenNames.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
            return $"\"{trimmed}\" is already in this group. Add a last name or initial.";
        return null;
    }

    [HttpGet("{id}/balances")]
    public async Task<ActionResult<GroupBalancesDto>> GetBalances(int id)
    {
        var group = await _db.Groups
            .Include(g => g.Members).ThenInclude(m => m.User)
            .Include(g => g.Expenses).ThenInclude(e => e.Shares)
            .Include(g => g.Expenses).ThenInclude(e => e.Payments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(g => g.Id == id);

        if (group is null) return NotFound();
        if (!group.Members.Any(m => m.UserId == CurrentUserId)) return Forbid();

        var settlements = await _db.Settlements.Where(s => s.GroupId == id).ToListAsync();

        var netBalances = BalanceCalculator.Calculate(group.Members.Select(m => m.UserId), group.Expenses, settlements);

        var nameLookup = group.Members.ToDictionary(m => m.UserId, m => m.User.Name);

        var balanceDtos = netBalances
            .Select(b => new MemberBalanceDto(b.Key, nameLookup[b.Key], Math.Round(b.Value, 2)))
            .ToList();

        var transactions = DebtSimplifier.Simplify(netBalances)
            .Select(t => new TransactionDto(t.FromUserId, nameLookup[t.FromUserId], t.ToUserId, nameLookup[t.ToUserId], t.Amount))
            .ToList();

        return Ok(new GroupBalancesDto(balanceDtos, transactions));
    }

    [HttpPost("{id}/settlements")]
    public async Task<IActionResult> RecordSettlement(int id, RecordSettlementRequest request)
    {
        var group = await _db.Groups.Include(g => g.Members).FirstOrDefaultAsync(g => g.Id == id);
        if (group is null) return NotFound();
        if (!group.Members.Any(m => m.UserId == CurrentUserId)) return Forbid();
        if (request.Amount <= 0) return BadRequest("Amount must be positive.");
        if (!IsWholeCents(request.Amount)) return BadRequest("Amounts can have at most 2 decimal places.");
        if (request.FromUserId == request.ToUserId) return BadRequest("A person can't pay themselves.");
        if (!group.Members.Any(m => m.UserId == request.FromUserId) || !group.Members.Any(m => m.UserId == request.ToUserId))
            return BadRequest("Both people must be members of the group.");

        _db.Settlements.Add(new Settlement
        {
            GroupId = id,
            FromUserId = request.FromUserId,
            ToUserId = request.ToUserId,
            Amount = request.Amount
        });
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
