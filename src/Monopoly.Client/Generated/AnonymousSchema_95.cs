using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_95
  {
    private const string type = "submit_action";
    private string requestId;
    private GameAction action;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public string RequestId 
    {
      get { return requestId; }
      set { this.requestId = value; }
    }

    public GameAction Action 
    {
      get { return action; }
      set { this.action = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}