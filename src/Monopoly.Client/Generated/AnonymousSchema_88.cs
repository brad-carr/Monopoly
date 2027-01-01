using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class AnonymousSchema_88
  {
    private const string type = "error";
    private string code;
    private string message;
    private Dictionary<string, dynamic>? additionalProperties;

    public string Type 
    {
      get { return type; }
    }

    public string Code 
    {
      get { return code; }
      set { this.code = value; }
    }

    public string Message 
    {
      get { return message; }
      set { this.message = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}