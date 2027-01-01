using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class OnlineUser
  {
    private string userId;
    private string displayName;
    private string? roomId;
    private Dictionary<string, dynamic>? additionalProperties;

    public string UserId 
    {
      get { return userId; }
      set { this.userId = value; }
    }

    public string DisplayName 
    {
      get { return displayName; }
      set { this.displayName = value; }
    }

    public string? RoomId 
    {
      get { return roomId; }
      set { this.roomId = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}