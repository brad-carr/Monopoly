using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_27
  {
    private const string type = "lobby_snapshot";
    private OnlineUser[] onlineUsers;
    private RoomSummary[] rooms;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public OnlineUser[] OnlineUsers 
    {
      get { return onlineUsers; }
      set { this.onlineUsers = value; }
    }

    public RoomSummary[] Rooms 
    {
      get { return rooms; }
      set { this.rooms = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}