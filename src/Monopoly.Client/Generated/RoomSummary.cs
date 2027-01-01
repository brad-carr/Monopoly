using System.Collections.Generic;


namespace Monopoly.Client.Generated
{
  public partial class RoomSummary
  {
    private string roomId;
    private string name;
    private string hostUserId;
    private AnonymousSchema_37 status;
    private int maxPlayers;
    private int botCount;
    private int? minRank;
    private RoomSeat[] seats;
    private Dictionary<string, dynamic>? additionalProperties;

    public string RoomId 
    {
      get { return roomId; }
      set { this.roomId = value; }
    }

    public string Name 
    {
      get { return name; }
      set { this.name = value; }
    }

    public string HostUserId 
    {
      get { return hostUserId; }
      set { this.hostUserId = value; }
    }

    public AnonymousSchema_37 Status 
    {
      get { return status; }
      set { this.status = value; }
    }

    public int MaxPlayers 
    {
      get { return maxPlayers; }
      set { this.maxPlayers = value; }
    }

    public int BotCount 
    {
      get { return botCount; }
      set { this.botCount = value; }
    }

    public int? MinRank 
    {
      get { return minRank; }
      set { this.minRank = value; }
    }

    public RoomSeat[] Seats 
    {
      get { return seats; }
      set { this.seats = value; }
    }

    public Dictionary<string, dynamic>? AdditionalProperties 
    {
      get { return additionalProperties; }
      set { this.additionalProperties = value; }
    }
  }
}