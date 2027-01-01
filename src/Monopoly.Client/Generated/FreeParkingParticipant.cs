using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class FreeParkingParticipant
  {
    private string accountId;
    private const AnonymousSchema_122 type = AnonymousSchema_122.FREE_PARKING;
    private int cash;
    private Dictionary<string, dynamic>? additionalProperties;

    public string AccountId 
    {
      get { return accountId; }
      set { this.accountId = value; }
    }

    public AnonymousSchema_122 Type 
    {
      get { return type; }
    }

    public int Cash 
    {
      get { return cash; }
      set { this.cash = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}