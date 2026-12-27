using Microsoft.AspNetCore.Http;
using NetForge.Server.Platform.Pagination;
using Shouldly;

namespace NetForge.Tests.Unit.Platform;

/// <summary>The numbers in a list's address come from outside, so every one of them has to end up usable.</summary>
public class PagedRequestTests
{
    [Theory]
    [InlineData("?page=3&pageSize=50", 3, 50)]
    [InlineData("?page=0&pageSize=0", 1, 1)]
    [InlineData("?page=-5&pageSize=-5", 1, 1)]
    [InlineData("?page=two&pageSize=many", 1, 20)]
    [InlineData("?pageSize=5000", 1, PagedRequest.MaxPageSize)]
    public async Task Page_and_size_are_kept_in_range(string query, int page, int pageSize)
    {
        var request = await BindAsync(query);

        request.Page.ShouldBe(page);
        request.PageSize.ShouldBe(pageSize);
    }

    [Fact]
    public async Task The_last_possible_page_still_has_a_place_to_start()
    {
        var request = await BindAsync($"?page={int.MaxValue}&pageSize={int.MaxValue}");

        ((long)(request.Page - 1) * request.PageSize).ShouldBeInRange(0, int.MaxValue);
    }

    private static async Task<PagedRequest> BindAsync(string query)
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString(query);
        return (await PagedRequest.BindAsync(context)).ShouldNotBeNull();
    }
}
