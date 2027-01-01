using System.Security.Claims;
using ExpenseSplitter.Api.Controllers;
using ExpenseSplitter.Core.DTOs;
using ExpenseSplitter.Core.Entities;
using ExpenseSplitter.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ExpenseSplitter.Tests;

public class GroupsControllerTests : IDisposable
{
    // Real SQLite (in memory) so database rules such as unique indexes are enforced.
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly AppDbContext _db;
    private readonly User _ann = NewUser("ann");
    private readonly User _bob = NewUser("bob");
    private readonly User _cat = NewUser("cat");

    public GroupsControllerTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _db.Users.AddRange(_ann, _bob, _cat);
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task CreateGroup_AddsCreatorAndMembers()
    {
        var group = await CreateGroup("bob@example.com", "cat@example.com");

        Assert.Equal(new[] { _ann.Id, _bob.Id, _cat.Id }, group.Members.Select(m => m.UserId).Order());
    }

    [Fact]
    public async Task CreateGroup_IgnoresBlankRepeatedAndOwnEmails()
    {
        var group = await CreateGroup("bob@example.com", " BOB@example.com ", "", "ann@example.com");

        Assert.Equal(new[] { _ann.Id, _bob.Id }, group.Members.Select(m => m.UserId).Order());
    }

    [Fact]
    public async Task CreateGroup_UnknownEmail_IsRejectedAndNothingIsSaved()
    {
        var result = await ControllerFor(_ann).CreateGroup(
            new CreateGroupRequest("Trip", null, new List<string> { "bob@example.com", "nobody@example.com" }));

        var badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Contains("nobody@example.com", (string)badRequest.Value!);
        Assert.DoesNotContain("bob@example.com", (string)badRequest.Value!);
        Assert.Empty(_db.Groups);
    }

    [Fact]
    public async Task AddMember_AddsPersonToExistingGroup()
    {
        var group = await CreateGroup();

        var result = await ControllerFor(_ann).AddMember(group.Id, new AddMemberRequest("bob@example.com"));

        Assert.IsType<NoContentResult>(result);
        Assert.True(await _db.GroupMembers.AnyAsync(m => m.GroupId == group.Id && m.UserId == _bob.Id));
    }

    [Fact]
    public async Task AddMember_AlreadyInGroup_ReturnsConflict()
    {
        var group = await CreateGroup("bob@example.com");

        var result = await ControllerFor(_ann).AddMember(group.Id, new AddMemberRequest("bob@example.com"));

        Assert.IsType<ConflictObjectResult>(result);
    }

    [Fact]
    public async Task AddMember_ByOutsider_IsForbidden()
    {
        var group = await CreateGroup();

        var result = await ControllerFor(_cat).AddMember(group.Id, new AddMemberRequest("cat@example.com"));

        Assert.IsType<ForbidResult>(result);
    }

    private static User NewUser(string name) =>
        new() { Name = name, Email = $"{name}@example.com", PasswordHash = "not-used" };

    private async Task<GroupDetailDto> CreateGroup(params string[] emails)
    {
        var result = await ControllerFor(_ann).CreateGroup(new CreateGroupRequest("Trip", null, emails.ToList()));
        return Assert.IsType<GroupDetailDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
    }

    private GroupsController ControllerFor(User user) => new(_db)
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()) }, "Test"))
            }
        }
    };
}
