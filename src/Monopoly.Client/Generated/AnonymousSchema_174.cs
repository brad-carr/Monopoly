using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_174
  {
    private const string type = "auction_closed";
    private int position;
    private string winnerAccountId;
    private int winningBid;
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

    public string WinnerAccountId 
    {
      get { return winnerAccountId; }
      set { this.winnerAccountId = value; }
    }

    public int WinningBid 
    {
      get { return winningBid; }
      set { this.winningBid = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}