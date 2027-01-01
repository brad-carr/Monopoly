using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_47
  {
    private const string type = "presence_updated";
    private OnlineUser[] onlineUsers;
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

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}