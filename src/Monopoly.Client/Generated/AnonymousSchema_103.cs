using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_103
  {
    private const string type = "place_auction_bid";
    private int position;
    private int amount;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public int Position 
    {
      get { return position; }
      set { this.position = value; }
    }

    public int Amount 
    {
      get { return amount; }
      set { this.amount = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}