
namespace Monopoly.Client.Generated
{
  public enum AnonymousSchema_182
  {
    DISCONNECTED,
    LEFT,
    TIMEOUT
  }

  public static class AnonymousSchema_182Extensions
  {
    public static string? GetValue(this AnonymousSchema_182 enumValue)
    {
      switch (enumValue)
      {
        case AnonymousSchema_182.DISCONNECTED: return "disconnected";
        case AnonymousSchema_182.LEFT: return "left";
        case AnonymousSchema_182.TIMEOUT: return "timeout";
      }
      return null;
    }

    public static AnonymousSchema_182? ToAnonymousSchema_182(dynamic? value)
    {
      switch (value)
      {
        case "disconnected": return AnonymousSchema_182.DISCONNECTED;
        case "left": return AnonymousSchema_182.LEFT;
        case "timeout": return AnonymousSchema_182.TIMEOUT;
      }
      return null;
    }
  }

}