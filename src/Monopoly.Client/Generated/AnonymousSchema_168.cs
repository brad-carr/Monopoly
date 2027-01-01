using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_168
  {
    private const string type = "auction_bid_placed";
    private int position;
    private string bidderAccountId;
    private int amount;
    private System.DateTimeOffset endsAt;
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

    public string BidderAccountId 
    {
      get { return bidderAccountId; }
      set { this.bidderAccountId = value; }
    }

    public int Amount 
    {
      get { return amount; }
      set { this.amount = value; }
    }

    public System.DateTimeOffset EndsAt 
    {
      get { return endsAt; }
      set { this.endsAt = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}