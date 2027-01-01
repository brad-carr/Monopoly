using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_1
  {
    private const string type = "identify";
    private string displayName;
    private string? preferredToken;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public string DisplayName 
    {
      get { return displayName; }
      set { this.displayName = value; }
    }

    public string? PreferredToken 
    {
      get { return preferredToken; }
      set { this.preferredToken = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}