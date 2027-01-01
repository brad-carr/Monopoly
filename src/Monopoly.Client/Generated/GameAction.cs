using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class GameAction
  {
    private string kind;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Kind 
    {
      get { return kind; }
      set { this.kind = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}