using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class RoomSeat
  {
    private string? userId;
    private string displayName;
    private string token;
    private bool isBot;
    private bool connected;
    private Dictionary<string, dynamic>? additionalProperties;

    public string? UserId 
    {
      get { return userId; }
      set { this.userId = value; }
    }

    public string DisplayName 
    {
      get { return displayName; }
      set { this.displayName = value; }
    }

    public string Token 
    {
      get { return token; }
      set { this.token = value; }
    }

    public bool IsBot 
    {
      get { return isBot; }
      set { this.isBot = value; }
    }

    public bool Connected 
    {
      get { return connected; }
      set { this.connected = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}