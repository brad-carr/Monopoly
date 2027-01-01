using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class GameView
  {
    private int turnNumber;
    private string currentPlayerId;
    private dynamic[] participants;
    private Dictionary<string, dynamic>? additionalProperties;

    public int TurnNumber 
    {
      get { return turnNumber; }
      set { this.turnNumber = value; }
    }

    public string CurrentPlayerId 
    {
      get { return currentPlayerId; }
      set { this.currentPlayerId = value; }
    }

    public dynamic[] Participants 
    {
      get { return participants; }
      set { this.participants = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}