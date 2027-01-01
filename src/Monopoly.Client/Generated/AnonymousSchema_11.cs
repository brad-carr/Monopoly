using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_11
  {
    private const string type = "join_room";
    private string roomId;
    private string? preferredToken;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public string RoomId 
    {
      get { return roomId; }
      set { this.roomId = value; }
    }

    public string? PreferredToken 
    {
      get { return preferredToken; }
      set { this.preferredToken = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}