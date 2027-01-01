
namespace Monopoly.Client.Generated
{
  public enum AssetStatus
  {
    MORTGAGED,
    OWNED,
    HOUSE_1,
    HOUSE_2,
    HOUSE_3,
    HOUSE_4,
    HOTEL
  }

  public static class AssetStatusExtensions
  {
    public static string? GetValue(this AssetStatus enumValue)
    {
      switch (enumValue)
      {
        case AssetStatus.MORTGAGED: return "mortgaged";
        case AssetStatus.OWNED: return "owned";
        case AssetStatus.HOUSE_1: return "house_1";
        case AssetStatus.HOUSE_2: return "house_2";
        case AssetStatus.HOUSE_3: return "house_3";
        case AssetStatus.HOUSE_4: return "house_4";
        case AssetStatus.HOTEL: return "hotel";
      }
      return null;
    }

    public static AssetStatus? ToAssetStatus(dynamic? value)
    {
      switch (value)
      {
        case "mortgaged": return AssetStatus.MORTGAGED;
        case "owned": return AssetStatus.OWNED;
        case "house_1": return AssetStatus.HOUSE_1;
        case "house_2": return AssetStatus.HOUSE_2;
        case "house_3": return AssetStatus.HOUSE_3;
        case "house_4": return AssetStatus.HOUSE_4;
        case "hotel": return AssetStatus.HOTEL;
      }
      return null;
    }
  }

}