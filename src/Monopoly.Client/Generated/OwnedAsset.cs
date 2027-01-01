using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class OwnedAsset
  {
    private int position;
    private AssetStatus status;
    private Dictionary<string, dynamic>? additionalProperties;

    public int Position 
    {
      get { return position; }
      set { this.position = value; }
    }

    public AssetStatus Status 
    {
      get { return status; }
      set { this.status = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}