using FluentAssertions;
using Helios.Shared.Application.Models;

namespace Helios.Shared.Tests.Application.Models;

public sealed class PagedResultTests
{
    private static PagedResult<string> Create(int page, int pageSize, int totalCount) =>
        PagedResult<string>.Create(["a", "b"], page, pageSize, totalCount);

    [Theory]
    [InlineData(100, 25, 4)]
    [InlineData(101, 25, 5)]
    [InlineData(1, 25, 1)]
    [InlineData(0, 25, 0)]
    [InlineData(24, 25, 1)]
    [InlineData(25, 25, 1)]
    public void TotalPages_IsCalculatedCorrectly(int totalCount, int pageSize, int expected)
    {
        Create(1, pageSize, totalCount).TotalPages.Should().Be(expected);
    }

    [Fact]
    public void HasNextPage_IsTrueWhenMorePagesExist()
    {
        Create(1, 25, 100).HasNextPage.Should().BeTrue();
        Create(4, 25, 100).HasNextPage.Should().BeFalse();
    }

    [Fact]
    public void HasPreviousPage_IsTrueFromSecondPage()
    {
        Create(1, 25, 100).HasPreviousPage.Should().BeFalse();
        Create(2, 25, 100).HasPreviousPage.Should().BeTrue();
    }

    [Fact]
    public void Create_ClampsInvalidPagingValues()
    {
        var result = PagedResult<string>.Create([], 0, 0, -5);

        result.Page.Should().Be(1);
        result.PageSize.Should().Be(1);
        result.TotalCount.Should().Be(0);
    }

    [Fact]
    public void Empty_HasNoItems()
    {
        var result = PagedResult<string>.Empty();

        result.Items.Should().BeEmpty();
        result.IsEmpty.Should().BeTrue();
        result.TotalCount.Should().Be(0);
        result.TotalPages.Should().Be(0);
        result.HasNextPage.Should().BeFalse();
        result.HasPreviousPage.Should().BeFalse();
        result.PageSize.Should().Be(PagedQuery.DefaultPageSize);
    }

    [Fact]
    public void Map_ProjectsItemsAndKeepsPaging()
    {
        var result = PagedResult<string>.Create(["a", "bb"], 2, 10, 42);

        var mapped = result.Map(item => item.Length);

        mapped.Items.Should().Equal(1, 2);
        mapped.Page.Should().Be(2);
        mapped.PageSize.Should().Be(10);
        mapped.TotalCount.Should().Be(42);
    }

    [Fact]
    public void Items_AreExposed()
    {
        Create(1, 25, 2).Items.Should().Equal("a", "b");
    }
}

public sealed class PagedQueryTests
{
    [Fact]
    public void Defaults_AreApplied()
    {
        var query = new PagedQuery();

        query.Page.Should().Be(1);
        query.PageSize.Should().Be(PagedQuery.DefaultPageSize);
        query.SortDirection.Should().Be(SortDirection.Asc);
        query.SortBy.Should().BeNull();
        query.SearchTerm.Should().BeNull();
        query.HasSearchTerm.Should().BeFalse();
        query.IsDescending.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(3, 3)]
    public void Page_IsClampedToMinimumOne(int input, int expected)
    {
        new PagedQuery { Page = input }.Page.Should().Be(expected);
    }

    [Theory]
    [InlineData(0, PagedQuery.DefaultPageSize)]
    [InlineData(-1, PagedQuery.DefaultPageSize)]
    [InlineData(50, 50)]
    [InlineData(1000, PagedQuery.MaxPageSize)]
    public void PageSize_IsClampedToMaximum(int input, int expected)
    {
        new PagedQuery { PageSize = input }.PageSize.Should().Be(expected);
    }

    [Fact]
    public void SkipAndTake_ReflectPaging()
    {
        var query = new PagedQuery { Page = 3, PageSize = 20 };

        query.Skip.Should().Be(40);
        query.Take.Should().Be(20);
    }

    [Fact]
    public void NormalizedSearchTerm_TrimsInput()
    {
        new PagedQuery { SearchTerm = "  Müller  " }.NormalizedSearchTerm.Should().Be("Müller");
        new PagedQuery { SearchTerm = "   " }.NormalizedSearchTerm.Should().BeNull();
    }

    [Fact]
    public void IsDescending_ReflectsSortDirection()
    {
        new PagedQuery { SortDirection = SortDirection.Desc }.IsDescending.Should().BeTrue();
    }
}
