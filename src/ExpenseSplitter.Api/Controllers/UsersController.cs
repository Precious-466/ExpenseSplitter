using ExpenseSplitter.Core.DTOs;
using ExpenseSplitter.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Api.Controllers;

[Route("api/[controller]")]
public class UsersController : ApiControllerBase
{
    private const int MaxResults = 20;

    private readonly AppDbContext _db;

    public UsersController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("search")]
    public async Task<ActionResult<List<UserSearchResultDto>>> Search(string? q)
    {
        var term = q?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(term)) return Ok(new List<UserSearchResultDto>());

        var users = await _db.Users
            .Where(u => u.Id != CurrentUserId && u.Email != null) // Guests stay private to their group.
            .Where(u => u.Name.ToLower().Contains(term) || u.Email!.StartsWith(term))
            .OrderBy(u => u.Name).ThenBy(u => u.Id)
            .Take(MaxResults)
            .Select(u => new UserSearchResultDto(u.Id, u.Name, u.Email!))
            .ToListAsync();

        return Ok(users);
    }
}
