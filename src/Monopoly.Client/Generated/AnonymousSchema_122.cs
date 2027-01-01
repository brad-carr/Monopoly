
namespace Monopoly.Client.Generated
{
  public enum AnonymousSchema_122
  {
    PLAYER,
    BANK,
    FREE_PARKING
  }

  public static class AnonymousSchema_122Extensions
  {
    public static string? GetValue(this AnonymousSchema_122 enumValue)
    {
      switch (enumValue)
      {
        case AnonymousSchema_122.PLAYER: return "player";
        case AnonymousSchema_122.BANK: return "bank";
        case AnonymousSchema_122.FREE_PARKING: return "free_parking";
      }
      return null;
    }

    public static AnonymousSchema_122? ToAnonymousSchema_122(dynamic? value)
    {
      switch (value)
      {
        case "player": return AnonymousSchema_122.PLAYER;
        case "bank": return AnonymousSchema_122.BANK;
        case "free_parking": return AnonymousSchema_122.FREE_PARKING;
      }
      return null;
    }
  }

}