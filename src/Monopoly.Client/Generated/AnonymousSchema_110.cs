
namespace Monopoly.Client.Generated
{
  public enum AnonymousSchema_110
  {
    ACCEPT,
    REJECT,
    NEVER
  }

  public static class AnonymousSchema_110Extensions
  {
    public static string? GetValue(this AnonymousSchema_110 enumValue)
    {
      switch (enumValue)
      {
        case AnonymousSchema_110.ACCEPT: return "accept";
        case AnonymousSchema_110.REJECT: return "reject";
        case AnonymousSchema_110.NEVER: return "never";
      }
      return null;
    }

    public static AnonymousSchema_110? ToAnonymousSchema_110(dynamic? value)
    {
      switch (value)
      {
        case "accept": return AnonymousSchema_110.ACCEPT;
        case "reject": return AnonymousSchema_110.REJECT;
        case "never": return AnonymousSchema_110.NEVER;
      }
      return null;
    }
  }

}