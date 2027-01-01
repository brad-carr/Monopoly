using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_150
  {
    private const string type = "action_deadline_updated";
    private string requestId;
    private string accountId;
    private System.DateTimeOffset expiresAt;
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

    public string AccountId 
    {
      get { return accountId; }
      set { this.accountId = value; }
    }

    public System.DateTimeOffset ExpiresAt 
    {
      get { return expiresAt; }
      set { this.expiresAt = value; }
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