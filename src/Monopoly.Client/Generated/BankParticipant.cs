using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class BankParticipant
  {
    private string accountId;
    private const AnonymousSchema_122 type = AnonymousSchema_122.BANK;
    private int cash;
    private OwnedAsset[] ownedAssets;
    private int houses;
    private int hotels;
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

    public OwnedAsset[] OwnedAssets 
    {
      get { return ownedAssets; }
      set { this.ownedAssets = value; }
    }

    public int Houses 
    {
      get { return houses; }
      set { this.houses = value; }
    }

    public int Hotels 
    {
      get { return hotels; }
      set { this.hotels = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}