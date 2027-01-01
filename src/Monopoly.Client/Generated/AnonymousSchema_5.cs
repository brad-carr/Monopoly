using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_5
  {
    private const string type = "create_room";
    private string name;
    private int maxPlayers;
    private int? botCount;
    private int? minRank;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public string Name 
    {
      get { return name; }
      set { this.name = value; }
    }

    public int MaxPlayers 
    {
      get { return maxPlayers; }
      set { this.maxPlayers = value; }
    }

    public int? BotCount 
    {
      get { return botCount; }
      set { this.botCount = value; }
    }

    public int? MinRank 
    {
      get { return minRank; }
      set { this.minRank = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}