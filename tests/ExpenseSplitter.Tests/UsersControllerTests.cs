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

public class UsersControllerTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly AppDbContext _db;
    private readonly User _me = new() { Name = "Ann Rai", Email = "ann@example.com", PasswordHash = "not-used" };

    public UsersControllerTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _db.Users.AddRange(
            _me,
            new User { Name = "Bob Rai", Email = "builder@example.com", PasswordHash = "not-used" },
            new User { Name = "Guest Rai" },
            new User { Name = "Cat Lama", Email = "cat@example.com", PasswordHash = "not-used" });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Theory]
    [InlineData("bob", "Bob Rai")]
    [InlineData(" BOB ", "Bob Rai")]
    [InlineData("lama", "Cat Lama")]
    [InlineData("builder@", "Bob Rai")]
    public async Task Search_FindsByNameOrEmail(string query, string expectedName)
    {
        Assert.Equal(expectedName, Assert.Single(await Search(query)).Name);
    }

    [Fact]
    public async Task Search_LeavesOutTheCurrentUserAndGuests()
    {
        Assert.Equal("Bob Rai", Assert.Single(await Search("rai")).Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("nobody")]
    [InlineData("%")]
    public async Task Search_BlankOrUnmatched_ReturnsNothing(string? query)
    {
        Assert.Empty(await Search(query));
    }

    private async Task<List<UserSearchResultDto>> Search(string? query)
    {
        var controller = new UsersController(_db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        new[] { new Claim(ClaimTypes.NameIdentifier, _me.Id.ToString()) }, "Test"))
                }
            }
        };
        var result = await controller.Search(query);
        return Assert.IsType<List<UserSearchResultDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);
    }
}
