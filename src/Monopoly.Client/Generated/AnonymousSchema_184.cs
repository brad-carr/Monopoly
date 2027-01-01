using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_184
  {
    private const string type = "game_over";
    private string winnerAccountId;
    private GameView view;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public string WinnerAccountId 
    {
      get { return winnerAccountId; }
      set { this.winnerAccountId = value; }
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