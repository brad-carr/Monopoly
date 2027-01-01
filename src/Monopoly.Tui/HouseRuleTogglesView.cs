using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

/// <summary>
/// Composable house-rule toggle group reusable across Settings and Create Room flows.
/// </summary>
public sealed class HouseRuleTogglesView : View
{
    private readonly Label _auctionLbl;
    private readonly Label _doubleGoLbl;
    private readonly Label _freeParkingLbl;
    private readonly Action<bool, bool, bool>? _onChanged;

    public bool AuctionOnDecline { get; private set; }
    public bool DoubleGoOnLanding { get; private set; }
    public bool FreeParkingPot { get; private set; }

    public HouseRuleTogglesView(
        bool auctionOnDecline = false,
        bool doubleGoOnLanding = false,
        bool freeParkingPot = true,
        Action<bool, bool, bool>? onChanged = null)
    {
        AuctionOnDecline = auctionOnDecline;
        DoubleGoOnLanding = doubleGoOnLanding;
        FreeParkingPot = freeParkingPot;
        _onChanged = onChanged;

        Width = Dim.Fill(1);
        Height = 3;
        CanFocus = true;

        _auctionLbl = new Label { X = 0, Y = 0, Width = Dim.Fill(), Height = 1, CanFocus = true };
        _doubleGoLbl = new Label { X = 0, Y = 1, Width = Dim.Fill(), Height = 1, CanFocus = true };
        _freeParkingLbl = new Label { X = 0, Y = 2, Width = Dim.Fill(), Height = 1, CanFocus = true };

        Wire(_auctionLbl, () => { AuctionOnDecline = !AuctionOnDecline; Changed(); });
        Wire(_doubleGoLbl, () => { DoubleGoOnLanding = !DoubleGoOnLanding; Changed(); });
        Wire(_freeParkingLbl, () => { FreeParkingPot = !FreeParkingPot; Changed(); });

        Add(_auctionLbl, _doubleGoLbl, _freeParkingLbl);
        Refresh();
    }

    private void Changed()
    {
        Refresh();
        _onChanged?.Invoke(AuctionOnDecline, DoubleGoOnLanding, FreeParkingPot);
    }

    private void Refresh()
    {
        _auctionLbl.Text = Format(AuctionOnDecline, "Auction on decline");
        _doubleGoLbl.Text = Format(DoubleGoOnLanding, $"Double GO on landing ({BoardView.ActiveCurrencySymbol}400)");
        _freeParkingLbl.Text = Format(FreeParkingPot, "Free Parking pot");
        _auctionLbl.SetNeedsDraw();
        _doubleGoLbl.SetNeedsDraw();
        _freeParkingLbl.SetNeedsDraw();
    }

    private static string Format(bool enabled, string label) =>
        $"{(enabled ? "[x]" : "[ ]")} {label}";

    private static void Wire(Label lbl, Action toggle)
    {
        lbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode is KeyCode.Space or KeyCode.Enter)
            {
                toggle();
                e.Handled = true;
            }
        };
        lbl.MouseEvent += (_, e) =>
        {
            if (e.Flags.HasFlag(MouseFlags.LeftButtonClicked))
            {
                toggle();
                e.Handled = true;
            }
        };
    }
}
