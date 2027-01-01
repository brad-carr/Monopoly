using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_55
  {
    private const string type = "game_started";
    private long serverTime;
    private string roomId;
    private string roomName;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public long ServerTime 
    {
      get { return serverTime; }
      set { this.serverTime = value; }
    }

    public string RoomId 
    {
      get { return roomId; }
      set { this.roomId = value; }
    }

    public string RoomName 
    {
      get { return roomName; }
      set { this.roomName = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}