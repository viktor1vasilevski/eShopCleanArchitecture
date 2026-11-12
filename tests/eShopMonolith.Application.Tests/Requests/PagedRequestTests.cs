using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Tests.Requests;

public sealed class PagedRequestTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(3, 3)]
    public void Page_below_one_is_clamped_to_one(int page, int expected)
    {
        Assert.Equal(expected, new PagedRequest { Page = page }.Page);
    }

    [Theory]
    [InlineData(PagedRequest.MaxPage + 1, PagedRequest.MaxPage)]
    [InlineData(int.MaxValue, PagedRequest.MaxPage)]
    public void Page_above_the_maximum_is_clamped_to_the_maximum(int page, int expected)
    {
        Assert.Equal(expected, new PagedRequest { Page = page }.Page);
    }

    [Fact]
    public void Skip_cannot_overflow_even_for_the_largest_page_and_page_size()
    {
        var request = new PagedRequest { Page = int.MaxValue, PageSize = int.MaxValue };

        Assert.Equal((PagedRequest.MaxPage - 1) * PagedRequest.MaxPageSize, request.Skip);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1000, PagedRequest.MaxPageSize)]
    [InlineData(25, 25)]
    public void Page_size_is_clamped_to_the_allowed_range(int pageSize, int expected)
    {
        Assert.Equal(expected, new PagedRequest { PageSize = pageSize }.PageSize);
    }

    [Fact]
    public void Skip_is_the_number_of_rows_on_earlier_pages()
    {
        Assert.Equal(40, new PagedRequest { Page = 3, PageSize = 20 }.Skip);
    }

    [Theory]
    [InlineData("   ", null)]
    [InlineData("  phone ", "phone")]
    public void Search_is_trimmed_and_blank_means_no_filter(string search, string? expected)
    {
        Assert.Equal(expected, new PagedRequest { Search = search }.Search);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(20, 1)]
    [InlineData(21, 2)]
    public void Total_pages_rounds_up_and_is_at_least_one(int totalCount, int expected)
    {
        var page = new PagedResult<int>([], Page: 1, PageSize: 20, totalCount);

        Assert.Equal(expected, page.TotalPages);
    }
}
