using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_82
  {
    private const string type = "lobby_chat_message";
    private string userId;
    private string from;
    private string text;
    private System.DateTimeOffset timestamp;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public string UserId 
    {
      get { return userId; }
      set { this.userId = value; }
    }

    public string From 
    {
      get { return from; }
      set { this.from = value; }
    }

    public string Text 
    {
      get { return text; }
      set { this.text = value; }
    }

    public System.DateTimeOffset Timestamp 
    {
      get { return timestamp; }
      set { this.timestamp = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}