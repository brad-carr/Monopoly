using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_143
  {
    private const string type = "action_requested";
    private string requestId;
    private string targetAccountId;
    private int? timeoutSeconds;
    private System.DateTimeOffset? expiresAt;
    private GameAction[] validActions;
    private GameView view;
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

    public string TargetAccountId 
    {
      get { return targetAccountId; }
      set { this.targetAccountId = value; }
    }

    public int? TimeoutSeconds 
    {
      get { return timeoutSeconds; }
      set { this.timeoutSeconds = value; }
    }

    public System.DateTimeOffset? ExpiresAt 
    {
      get { return expiresAt; }
      set { this.expiresAt = value; }
    }

    public GameAction[] ValidActions 
    {
      get { return validActions; }
      set { this.validActions = value; }
    }

    public GameView View 
    {
      get { return view; }
      set { this.view = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}