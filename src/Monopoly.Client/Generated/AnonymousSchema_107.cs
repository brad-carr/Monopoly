using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_107
  {
    private const string type = "trade_response";
    private string requestId;
    private AnonymousSchema_110 decision;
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

    public AnonymousSchema_110 Decision 
    {
      get { return decision; }
      set { this.decision = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}