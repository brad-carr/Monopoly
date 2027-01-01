using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_99
  {
    private const string type = "action_activity";
    private string requestId;
    private string? activity;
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

    public string? Activity 
    {
      get { return activity; }
      set { this.activity = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}