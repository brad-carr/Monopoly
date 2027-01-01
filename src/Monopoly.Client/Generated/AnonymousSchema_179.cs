using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_179
  {
    private const string type = "player_retired";
    private string accountId;
    private AnonymousSchema_182 reason;
    private string botName;
    private GameView view;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public string AccountId 
    {
      get { return accountId; }
      set { this.accountId = value; }
    }

    public AnonymousSchema_182 Reason 
    {
      get { return reason; }
      set { this.reason = value; }
    }

    public string BotName 
    {
      get { return botName; }
      set { this.botName = value; }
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