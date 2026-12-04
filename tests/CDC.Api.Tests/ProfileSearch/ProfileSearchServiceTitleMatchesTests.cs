using CDC.Api.Features.ProfileSearch;
using CDC.Api.Features.ProfileSearch.Dtos;
using FluentAssertions;

namespace CDC.Api.Tests.ProfileSearch;

// Parity tests for the legacy ProfileInfoList.TitleMatchesWords behaviour in D2R2-2026-08-17.
public class ProfileSearchServiceTitleMatchesTests
{
    [Theory]
    [InlineData("Avian influenza in poultry", "avian influenza", true)]
    [InlineData("Avian influenza in poultry", "AVIAN INFLUENZA", true)]
    [InlineData("Avian influenza in poultry", "  avian influenza  ", true)]
    [InlineData("Avian metapneumovirus and influenza", "avian influenza", false)]
    [InlineData("Influenza avian", "avian influenza", false)]
    public void ExactWordOrPhrase_MatchesTheWholeSearchTextAsOneSubstring(string title, string searchText, bool expected) =>
        ProfileSearchService.TitleMatches(title, searchText, SearchForType.ExactWordOrPhrase).Should().Be(expected);

    [Theory]
    [InlineData("Avian influenza surveillance in poultry", "avian influenza surveillance", true)]
    [InlineData("Surveillance of influenza in avian species", "avian influenza surveillance", true)]
    [InlineData("Avian  influenza   surveillance", "avian   influenza  surveillance", true)]
    [InlineData("Avian influenza in poultry", "avian influenza surveillance", false)]
    public void AllWords_RequiresEveryWordInAnyOrder(string title, string searchText, bool expected) =>
        ProfileSearchService.TitleMatches(title, searchText, SearchForType.AllWords).Should().Be(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptySearchText_MatchesEverything_InBothModes(string? searchText)
    {
        ProfileSearchService.TitleMatches("Bovine tuberculosis", searchText, SearchForType.ExactWordOrPhrase).Should().BeTrue();
        ProfileSearchService.TitleMatches("Bovine tuberculosis", searchText, SearchForType.AllWords).Should().BeTrue();
    }

    [Fact]
    public void ASingleWord_BehavesIdenticallyInBothModes()
    {
        ProfileSearchService.TitleMatches("Avian influenza", "influenza", SearchForType.ExactWordOrPhrase).Should().BeTrue();
        ProfileSearchService.TitleMatches("Avian influenza", "influenza", SearchForType.AllWords).Should().BeTrue();
    }

    // Titles are stored as HTML by the legacy editor; these are real ones. The phrase has to match what a reader sees.
    [Theory]
    [InlineData("<p>African&nbsp;Swine Fever (ASF)</p>", "African Swine fever", true)]
    [InlineData("<p>African&nbsp;Swine Fever (ASF)</p>", "african swine fever (asf)", true)]
    [InlineData("<p>Classical&nbsp;Swine Fever (CSF)</p>", "African Swine fever", false)]
    [InlineData("<p><em>Fasciola hepatica&nbsp;</em>(Liver Fluke)</p>", "Fasciola hepatica (Liver Fluke)", true)]
    [InlineData("<p><em>Fasciola hepatica&nbsp;</em>(Liver Fluke)</p>", "hepatica liver", false)]
    [InlineData("<p>Brucellosis (<em>Brucella ovis </em>- sheep)&nbsp;</p>", "Brucella ovis - sheep", true)]
    [InlineData("<p>H<sub>2</sub>O disease</p>", "H2O disease", true)]
    [InlineData("<p>Line one<br />Line two</p>", "two one", false)]
    [InlineData("<p>Line one<br />Line two</p>", "one Line", true)]
    [InlineData("<p>Foot</p><p>and mouth</p>", "Foot and mouth", true)]
    [InlineData("<p>Brucellosis &amp; Anthrax</p>", "Brucellosis & Anthrax", true)]
    [InlineData("African\u00A0Swine Fever", "African Swine Fever", true)]
    public void ExactWordOrPhrase_MatchesTheTextAReaderSees_NotTheStoredHtml(string title, string searchText, bool expected) =>
        ProfileSearchService.TitleMatches(title, searchText, SearchForType.ExactWordOrPhrase).Should().Be(expected);

    [Theory]
    [InlineData("<p>African&nbsp;Swine Fever (ASF)</p>", "African Swine fever", true)]
    [InlineData("<p>African&nbsp;Swine Fever (ASF)</p>", "fever swine african", true)]
    [InlineData("<p>African&nbsp;Swine Fever (ASF)</p>", "African horse", false)]
    [InlineData("<p>Swine Influenza (Swine flu)</p>", "swine\u00A0flu", true)]
    public void AllWords_MatchesTheTextAReaderSees_NotTheStoredHtml(string title, string searchText, bool expected) =>
        ProfileSearchService.TitleMatches(title, searchText, SearchForType.AllWords).Should().Be(expected);

    // A search for a tag name used to match every title that had the tag.
    [Theory]
    [InlineData("p")]
    [InlineData("em")]
    [InlineData("br")]
    [InlineData("sub")]
    [InlineData("nbsp")]
    public void SearchText_DoesNotMatchMarkupThatIsNotVisible(string searchText)
    {
        const string Title = "<p><em>Fasciola&nbsp;</em>(Liver Fluke)<br /></p>";

        ProfileSearchService.TitleMatches(Title, searchText, SearchForType.ExactWordOrPhrase).Should().BeFalse();
        ProfileSearchService.TitleMatches(Title, searchText, SearchForType.AllWords).Should().BeFalse();
    }

    [Fact]
    public void SearchText_StillMatchesAWordThatIsVisible()
    {
        ProfileSearchService.TitleMatches("<p>Pest (<em>Peste</em>)</p>", "p", SearchForType.ExactWordOrPhrase).Should().BeTrue();
    }

    [Fact]
    public void ARunOfSpacesInTheSearchText_IsOneSpace_InBothModes()
    {
        ProfileSearchService.TitleMatches("Avian influenza", "avian     influenza", SearchForType.ExactWordOrPhrase).Should().BeTrue();
        ProfileSearchService.TitleMatches("Avian influenza", "avian     influenza", SearchForType.AllWords).Should().BeTrue();
    }

    [Theory]
    [InlineData("<p></p>")]
    [InlineData("<br />")]
    [InlineData("&nbsp;")]
    public void ASearchTextThatReducesToNoText_IsTreatedAsNoSearch_InBothModes(string searchText)
    {
        ProfileSearchService.TitleMatches("Avian influenza", searchText, SearchForType.ExactWordOrPhrase).Should().BeTrue();
        ProfileSearchService.TitleMatches("Avian influenza", searchText, SearchForType.AllWords).Should().BeTrue();
    }
}
