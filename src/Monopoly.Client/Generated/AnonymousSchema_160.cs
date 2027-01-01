using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_160
  {
    private const string type = "auction_started";
    private int position;
    private int startingBid;
    private int idleGraceSeconds;
    private System.DateTimeOffset endsAt;
    private string[] eligibleAccountIds;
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

    public int StartingBid 
    {
      get { return startingBid; }
      set { this.startingBid = value; }
    }

    public int IdleGraceSeconds 
    {
      get { return idleGraceSeconds; }
      set { this.idleGraceSeconds = value; }
    }

    public System.DateTimeOffset EndsAt 
    {
      get { return endsAt; }
      set { this.endsAt = value; }
    }

    public string[] EligibleAccountIds 
    {
      get { return eligibleAccountIds; }
      set { this.eligibleAccountIds = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}