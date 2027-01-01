using Monopoly.Core.Data;

namespace Monopoly.Core.Tests;

public sealed class EditionLoaderTests
{
    [Fact]
    public void Load_UkEdition_LoadsMetadataTilesAndDecks()
    {
        var data = EditionLoader.Load("uk");
        Assert.Equal("uk", data.Code);
        Assert.Equal("UK Edition", data.Name);
        Assert.Equal("£", data.CurrencySymbol);
        Assert.Equal(40, data.Board.Tiles.Count);
        Assert.Equal(16, data.ChanceCards.Count);
        Assert.Equal(16, data.CommunityChestCards.Count);
    }

    [Fact]
    public void Load_UkEdition_ResolvesAllPlaceholdersAndTargetTileIds()
    {
        var data = EditionLoader.Load("uk");
        foreach (var card in data.ChanceCards.Concat(data.CommunityChestCards))
        {
            Assert.DoesNotContain("{", card.Text);
            Assert.DoesNotContain("}", card.Text);
        }

        var trafalgar = Assert.Single(data.ChanceCards, c => c.Id == "advance_to_trafalgar");
        Assert.Equal(24, trafalgar.TargetPosition);
        Assert.Equal("Advance to Trafalgar Square. If you pass Go, collect £200.", trafalgar.Text);

        var mayfair = Assert.Single(data.ChanceCards, c => c.Id == "advance_to_mayfair");
        Assert.Equal(39, mayfair.TargetPosition);
        Assert.Equal("Advance to Mayfair.", mayfair.Text);
    }

    [Fact]
    public void LoadBoard_NormalizesWhitespaceAndCasing()
    {
        var board = EditionLoader.LoadBoard("  UK  ");
        Assert.Equal(40, board.Tiles.Count);
    }

    [Fact]
    public void LoadBoard_UnknownEdition_ThrowsFileNotFoundException()
    {
        var ex = Assert.Throws<FileNotFoundException>(() => EditionLoader.LoadBoard("mars"));
        Assert.Contains("edition.mars.json", ex.Message);
    }

    [Fact]
    public void Load_UsEdition_ResolvesNamesAndDollarCurrency()
    {
        var data = EditionLoader.Load("us");
        Assert.Equal("us", data.Code);
        Assert.Equal("US Edition", data.Name);
        Assert.Equal("$", data.CurrencySymbol);
        Assert.Equal(40, data.Board.Tiles.Count);

        foreach (var card in data.ChanceCards.Concat(data.CommunityChestCards))
        {
            Assert.DoesNotContain("{", card.Text);
            Assert.DoesNotContain("}", card.Text);
        }

        var illinois = Assert.Single(data.ChanceCards, c => c.Id == "advance_to_trafalgar");
        Assert.Equal(24, illinois.TargetPosition);
        Assert.Equal("Advance to Illinois Avenue. If you pass Go, collect $200.", illinois.Text);

        var boardwalk = Assert.Single(data.ChanceCards, c => c.Id == "advance_to_mayfair");
        Assert.Equal(39, boardwalk.TargetPosition);
        Assert.Equal("Advance to Boardwalk.", boardwalk.Text);
    }

    [Fact]
    public void ListAvailableEditions_IncludesUkUsFrDeLtCh()
    {
        var editions = EditionLoader.ListAvailableEditions();
        Assert.Contains(editions, e => e.Code == "uk" && e.CurrencySymbol == "£");
        Assert.Contains(editions, e => e.Code == "us" && e.CurrencySymbol == "$");
        Assert.Contains(editions, e => e.Code == "fr" && e.CurrencySymbol == "€");
        Assert.Contains(editions, e => e.Code == "de" && e.CurrencySymbol == "€");
        Assert.Contains(editions, e => e.Code == "lt" && e.CurrencySymbol == "€");
        Assert.Contains(editions, e => e.Code == "ch" && e.CurrencySymbol == "F");
    }

    [Theory]
    [InlineData("uk")]
    [InlineData("us")]
    [InlineData("fr")]
    [InlineData("de")]
    [InlineData("lt")]
    [InlineData("ch")]
    public void Load_AllAvailableEditions_Have40TilesAndNoUnresolvedPlaceholders(string code)
    {
        var data = EditionLoader.Load(code);
        Assert.Equal(code, data.Code);
        Assert.Equal(40, data.Board.Tiles.Count);
        foreach (var card in data.ChanceCards.Concat(data.CommunityChestCards))
        {
            Assert.DoesNotContain("{", card.Text);
            Assert.DoesNotContain("}", card.Text);
        }
    }

    [Theory]
    [InlineData("en-US", "us")]
    [InlineData("en-GB", "uk")]
    [InlineData("fr-FR", "fr")]
    [InlineData("de-DE", "de")]
    [InlineData("lt-LT", "lt")]
    [InlineData("de-CH", "ch")]
    public void DetectDefaultEdition_MapsKnownRegions(string culture, string expected)
    {
        Assert.Equal(expected, EditionLoader.DetectDefaultEdition(new System.Globalization.RegionInfo(culture)));
    }
}
