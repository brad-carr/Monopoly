using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_21
  {
    private const string type = "welcome";
    private long serverTime;
    private string protocolVersion;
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

    public string ProtocolVersion 
    {
      get { return protocolVersion; }
      set { this.protocolVersion = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}