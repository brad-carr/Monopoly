namespace Monopoly.Core.Model;

public sealed record GameRules(
    bool AuctionOnDecline = false,
    bool FreeParkingPot = false,
    bool DoubleGoOnLanding = false,
    bool ClassicTenPercentIncomeTax = false,
    int StartingCash = 1500,
    int GoSalary = 200,
    int JailFine = 50,
    int AuctionMinIncrement = 10);
