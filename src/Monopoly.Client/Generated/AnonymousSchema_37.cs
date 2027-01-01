
namespace Monopoly.Client.Generated
{
  public enum AnonymousSchema_37
  {
    WAITING,
    PLAYING,
    FINISHED
  }

  public static class AnonymousSchema_37Extensions
  {
    public static string? GetValue(this AnonymousSchema_37 enumValue)
    {
      switch (enumValue)
      {
        case AnonymousSchema_37.WAITING: return "waiting";
        case AnonymousSchema_37.PLAYING: return "playing";
        case AnonymousSchema_37.FINISHED: return "finished";
      }
      return null;
    }

    public static AnonymousSchema_37? ToAnonymousSchema_37(dynamic? value)
    {
      switch (value)
      {
        case "waiting": return AnonymousSchema_37.WAITING;
        case "playing": return AnonymousSchema_37.PLAYING;
        case "finished": return AnonymousSchema_37.FINISHED;
      }
      return null;
    }
  }

}