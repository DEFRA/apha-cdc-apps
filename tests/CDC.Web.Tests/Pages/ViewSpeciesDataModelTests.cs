using CDC.Web.Models;
using CDC.Web.Pages;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CDC.Web.Tests.Pages;

public class ViewSpeciesDataModelTests
{
    private static readonly Guid CattleId = Guid.Parse("6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f");
    private static readonly Guid DairyId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid RetiredId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public async Task OnGetAsync_BuildsTree_FromActiveSpeciesOnly()
    {
        IReadOnlyList<SpeciesDto> species =
        [
            new SpeciesDto { Id = CattleId, ParentId = Guid.Empty, Description = "Cattle", IsActive = true, IsInUse = true },
            new SpeciesDto { Id = DairyId, ParentId = CattleId, Description = "Dairy cattle", IsActive = true, IsInUse = true },
            new SpeciesDto { Id = RetiredId, ParentId = Guid.Empty, Description = "Retired species", IsActive = false, IsInUse = false }
        ];
        var pageModel = CreatePageModel(new FakeSpeciesApiService(species));

        await pageModel.OnGetAsync(CancellationToken.None);

        Assert.False(pageModel.HasError);
        var root = Assert.Single(pageModel.SpeciesTree.Nodes);
        Assert.Equal("Cattle", root.Label);
        Assert.True(root.Expanded);
        var child = Assert.Single(root.Children);
        Assert.Equal("Dairy cattle", child.Label);
    }

    // The legacy page opened every node, not just the top level.
    [Fact]
    public async Task OnGetAsync_ExpandsEveryBranchOfTheTree()
    {
        IReadOnlyList<SpeciesDto> species =
        [
            new SpeciesDto { Id = CattleId, ParentId = Guid.Empty, Description = "Cattle", IsActive = true, IsInUse = true },
            new SpeciesDto { Id = DairyId, ParentId = CattleId, Description = "Dairy cattle", IsActive = true, IsInUse = true },
            new SpeciesDto { Id = Guid.NewGuid(), ParentId = DairyId, Description = "Holstein", IsActive = true, IsInUse = true }
        ];
        var pageModel = CreatePageModel(new FakeSpeciesApiService(species));

        await pageModel.OnGetAsync(CancellationToken.None);

        var cattle = Assert.Single(pageModel.SpeciesTree.Nodes);
        var dairy = Assert.Single(cattle.Children);
        Assert.True(cattle.Expanded);
        Assert.True(dairy.Expanded);
    }

    // The legacy page listed the species in SequenceNumber order (Mammals, Birds ...), not A to Z.
    [Fact]
    public async Task OnGetAsync_ListsTheSpeciesInTheOrderTheApiReturnsThem()
    {
        IReadOnlyList<SpeciesDto> species =
        [
            new SpeciesDto { Id = CattleId, ParentId = Guid.Empty, Description = "Mammals", IsActive = true, IsInUse = true },
            new SpeciesDto { Id = Guid.NewGuid(), ParentId = Guid.Empty, Description = "Birds", IsActive = true, IsInUse = true },
            new SpeciesDto { Id = Guid.NewGuid(), ParentId = Guid.Empty, Description = "Amphibians", IsActive = true, IsInUse = true },
            new SpeciesDto { Id = DairyId, ParentId = CattleId, Description = "Sheep", IsActive = true, IsInUse = true },
            new SpeciesDto { Id = Guid.NewGuid(), ParentId = CattleId, Description = "Cattle", IsActive = true, IsInUse = true }
        ];
        var pageModel = CreatePageModel(new FakeSpeciesApiService(species));

        await pageModel.OnGetAsync(CancellationToken.None);

        Assert.Equal(["Mammals", "Birds", "Amphibians"], pageModel.SpeciesTree.Nodes.Select(node => node.Label));
        Assert.Equal(["Sheep", "Cattle"], pageModel.SpeciesTree.Nodes[0].Children.Select(node => node.Label));
    }

    [Fact]
    public async Task OnGetAsync_SetsError_WhenApiCallFails()
    {
        var pageModel = CreatePageModel(
            new FakeSpeciesApiService(throwOnGetAllSpecies: new HttpRequestException("connection refused")));

        await pageModel.OnGetAsync(CancellationToken.None);

        Assert.True(pageModel.HasError);
        Assert.False(string.IsNullOrWhiteSpace(pageModel.ErrorMessage));
        Assert.Empty(pageModel.SpeciesTree.Nodes);
    }

    [Fact]
    public async Task OnGetAsync_ProducesEmptyTree_WhenNoSpeciesAreActive()
    {
        IReadOnlyList<SpeciesDto> species =
        [
            new SpeciesDto { Id = RetiredId, ParentId = Guid.Empty, Description = "Retired species", IsActive = false, IsInUse = false }
        ];
        var pageModel = CreatePageModel(new FakeSpeciesApiService(species));

        await pageModel.OnGetAsync(CancellationToken.None);

        Assert.False(pageModel.HasError);
        Assert.Empty(pageModel.SpeciesTree.Nodes);
    }

    [Fact]
    public async Task OnGetAsync_RedirectsToEditSpecies_WhenASpeciesIsSelected()
    {
        var pageModel = CreatePageModel(new FakeSpeciesApiService());
        pageModel.Species = CattleId.ToString();

        var result = await pageModel.OnGetAsync(CancellationToken.None);

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("/EditSpecies", redirect.PageName);
        Assert.Equal(CattleId, Assert.IsType<Guid>(redirect.RouteValues!["speciesId"]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-guid")]
    public async Task OnGetAsync_AsksForASpecies_InTheLegacyWords_WhenViewDataIsPressedWithNoneSelected(string? species)
    {
        var pageModel = CreatePageModel(new FakeSpeciesApiService());
        pageModel.Species = species;
        pageModel.ViewRequested = true;

        var result = await pageModel.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Please select a species to view", pageModel.SelectionErrorMessage);
    }

    [Fact]
    public async Task OnGetAsync_ShowsNoSelectionMessage_OnTheFirstVisit()
    {
        var pageModel = CreatePageModel(new FakeSpeciesApiService());

        await pageModel.OnGetAsync(CancellationToken.None);

        Assert.Null(pageModel.SelectionErrorMessage);
    }

    private static ViewSpeciesDataModel CreatePageModel(FakeSpeciesApiService speciesApiService) =>
        new(speciesApiService, new AlwaysEnabledLogger<ViewSpeciesDataModel>());
}
