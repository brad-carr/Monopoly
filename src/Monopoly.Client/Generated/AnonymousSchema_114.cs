using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_114
  {
    private const string type = "event_occurred";
    private int sequence;
    private GameEvent gameEvent;
    private GameView view;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public int Sequence 
    {
      get { return sequence; }
      set { this.sequence = value; }
    }

    public GameEvent GameEvent 
    {
      get { return gameEvent; }
      set { this.gameEvent = value; }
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