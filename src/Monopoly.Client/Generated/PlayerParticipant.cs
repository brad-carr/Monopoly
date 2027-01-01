using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class PlayerParticipant
  {
    private string accountId;
    private const AnonymousSchema_122 type = AnonymousSchema_122.PLAYER;
    private int cash;
    private string displayName;
    private OwnedAsset[] ownedAssets;
    private int pillIndex;
    private string token;
    private int position;
    private bool inJail;
    private int jailTurns;
    private int jailCards;
    private bool isBankrupt;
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

    public string DisplayName 
    {
      get { return displayName; }
      set { this.displayName = value; }
    }

    public OwnedAsset[] OwnedAssets 
    {
      get { return ownedAssets; }
      set { this.ownedAssets = value; }
    }

    public int PillIndex 
    {
      get { return pillIndex; }
      set { this.pillIndex = value; }
    }

    public string Token 
    {
      get { return token; }
      set { this.token = value; }
    }

    public int Position 
    {
      get { return position; }
      set { this.position = value; }
    }

    public bool InJail 
    {
      get { return inJail; }
      set { this.inJail = value; }
    }

    public int JailTurns 
    {
      get { return jailTurns; }
      set { this.jailTurns = value; }
    }

    public int JailCards 
    {
      get { return jailCards; }
      set { this.jailCards = value; }
    }

    public bool IsBankrupt 
    {
      get { return isBankrupt; }
      set { this.isBankrupt = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}