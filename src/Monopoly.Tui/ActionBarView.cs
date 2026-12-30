using Terminal.Gui.Drawing;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

/// <summary>
/// Self-contained 3-row sculpted game bar:
/// row 0 = transparent animation lane (delayed footballer/ball + shimmering portals),
/// row 1 = Powerline badge + contextual options + half-pipe pit + [Q] Quit,
/// row 2 = full-width top shim connecting badge and bar colors seamlessly.
/// </summary>
public sealed class ActionBarView : View
{
    public const int BarWidth = 122;
    public const int BarHeight = 3;
    public const int BarSidePadding = 2;

    private object? _walkerTimeout;
    private Label? _walkerLbl;
    private Label? _ballLbl;
    private Func<Key, bool>? _keyHandler;
    private string _currentBadge = "Welcome!";
    private IReadOnlyList<(KeyCode Key, string KeyLabel, string Label, Action Handler)> _currentOptions = [];
    private Action? _currentOnQuit;

    public static (int PitStart, int PitEnd) GetPitBounds(int startX) =>
        (startX, 114 - BarSidePadding - 1);

    public ActionBarView()
    {
        Height = BarHeight;
        Width = BarWidth;
    }

    public bool HandleKey(Key key) => _keyHandler?.Invoke(key) ?? false;

    public void StopAnimation()
    {
        if (_walkerTimeout is not null)
        {
            App?.RemoveTimeout(_walkerTimeout);
            _walkerTimeout = null;
        }
        if (_walkerLbl is not null)
            _walkerLbl.Visible = false;
        if (_ballLbl is not null)
            _ballLbl.Visible = false;
        SetNeedsDraw();
    }

    public void RefreshTheme() => Show(_currentBadge, _currentOptions, _currentOnQuit);

    public void Show(
        string badgeText,
        IReadOnlyList<(KeyCode Key, string KeyLabel, string Label, Action Handler)> options,
        Action? onQuit)
    {
        StopAnimation();
        _currentBadge = badgeText;
        _currentOptions = options;
        _currentOnQuit = onQuit;
        Height = BarHeight;
        RemoveAll();

        var barBg = MonopolyTheme.ActionBarBg;
        var badgeBg = MonopolyTheme.ActionBarBadgeBg;
        var badgeFg = MonopolyTheme.ActionBarBadgeFg;
        var termBg = MonopolyTheme.EffectiveTerminalBg;

        var barFill = new Label
        {
            X = 0,
            Y = 1,
            Width = BarWidth,
            Height = 1,
            Text = new string(' ', BarWidth),
        };
        barFill.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, barBg)));
        Add(barFill);

        var x = 0;
        void AddSeg(string text, Color fg, Color segBg, Action? onClick = null)
        {
            var lbl = new Label { X = x, Y = 1, Width = text.Length, Height = 1, Text = text };
            lbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(fg, segBg)));
            if (onClick is not null)
                lbl.MouseEvent += (_, e) =>
                {
                    if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                    {
                        e.Handled = true;
                        onClick();
                    }
                };
            Add(lbl);
            x += text.Length;
        }

        AddSeg(badgeText, badgeFg, badgeBg);
        AddSeg("", badgeBg, barBg);
        AddSeg(" ", Color.Gray, barBg);
        foreach (var (_, keyLabel, label, handler) in options)
        {
            AddSeg($"[{keyLabel}]", MonopolyTheme.ActionBarKeyFg, barBg, handler);
            AddSeg($" {label}  ", MonopolyTheme.Text, barBg, handler);
        }

        AddHalfPipeAndShim(x, badgeBg, barBg, badgeText.Length, termBg);
        AddQuitHint(barBg, onQuit);

        _keyHandler = key =>
        {
            var k = key.KeyCode;
            foreach (var (optKey, _, _, handler) in options)
            {
                if (k == optKey)
                {
                    handler();
                    return true;
                }
            }
            if (k == KeyCode.Q && onQuit is not null)
            {
                onQuit();
                return true;
            }
            return false;
        };

        if (options.Count > 0 || badgeText == "Game Over")
            StartWalker(x, termBg);

        SetNeedsLayout();
        SetNeedsDraw();
    }

    private void AddHalfPipeAndShim(int startX, Color badgeBg, Color barBg, int badgeLen, Color termBg)
    {
        var (pitStart, pitEnd) = GetPitBounds(startX);
        if (pitStart < pitEnd)
        {
            var leftRamp = new Label { X = pitStart, Y = 1, Width = 1, Height = 1, Text = "◣" };
            leftRamp.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(barBg, termBg)));
            Add(leftRamp);

            if (pitEnd - pitStart - 1 > 0)
            {
                var pitFill = new Label
                {
                    X = pitStart + 1,
                    Y = 1,
                    Width = pitEnd - pitStart - 1,
                    Height = 1,
                    Text = new string(' ', pitEnd - pitStart - 1),
                };
                pitFill.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(termBg, termBg)));
                Add(pitFill);
            }

            var rightRamp = new Label { X = pitEnd, Y = 1, Width = 1, Height = 1, Text = "◢" };
            rightRamp.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(barBg, termBg)));
            Add(rightRamp);
        }

        var pillShim = new Label { X = 0, Y = 2, Width = badgeLen, Height = 1, Text = new string('▔', badgeLen) };
        pillShim.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(badgeBg, termBg)));
        var barShim = new Label { X = badgeLen, Y = 2, Width = BarWidth - badgeLen, Height = 1, Text = new string('▔', BarWidth - badgeLen) };
        barShim.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(barBg, termBg)));
        Add(pillShim, barShim);
    }

    private void AddQuitHint(Color barBg, Action? onQuit)
    {
        var qLbl = new Label { X = 114, Y = 1, Width = 3, Height = 1, Text = "[Q]" };
        qLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(
            MonopolyTheme.ActionBarKeyFg, barBg)));
        var quitLbl = new Label { X = 117, Y = 1, Width = 5, Height = 1, Text = " Quit" };
        quitLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(
            MonopolyTheme.Text, barBg)));
        if (onQuit is not null)
        {
            qLbl.MouseEvent += (_, e) =>
            {
                if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                {
                    e.Handled = true;
                    onQuit();
                }
            };
            quitLbl.MouseEvent += (_, e) =>
            {
                if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                {
                    e.Handled = true;
                    onQuit();
                }
            };
        }
        Add(qLbl, quitLbl);
    }

    private void StartWalker(int walkerStart, Color bg)
    {
        var walkerEnd = 109;
        if (walkerEnd <= walkerStart + 4)
            return;

        string[] ballFrames = ["◐", "◓", "◑", "◒"];
        string[] portalFrames = ["·", "o", "O"];
        Color[] leftPortalColors = [Color.BrightCyan, Color.BrightBlue, Color.BrightMagenta];
        Color[] rightPortalColors = [MonopolyTheme.Gold, Color.BrightYellow, Color.BrightRed];
        var portalColorIdx = 0;

        var walkerX = walkerEnd;
        var walkerY = 1;
        var ballPos = (double)(walkerEnd - 2);
        var ballY = 1;
        var ballVel = 0.0;
        var ballFrame = 0;
        var runFrame = 0;
        var phase = 0;

        var ballLbl = new Label { X = (int)ballPos, Y = 1, Width = 1, Height = 1, Text = ballFrames[0], Visible = false };
        ballLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.Gray, bg)));
        Add(ballLbl);
        _ballLbl = ballLbl;

        var walkerLbl = new Label { X = walkerX, Y = 1, Width = 2, Height = 1, Text = "🚶", Visible = false };
        walkerLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, bg)));
        Add(walkerLbl);
        _walkerLbl = walkerLbl;

        var leftPortalLbl = new Label { X = 0, Y = 0, Width = 1, Height = 1, Text = "·", Visible = false };
        var rightPortalLbl = new Label { X = 120, Y = 0, Width = 1, Height = 1, Text = "·", Visible = false };
        Add(leftPortalLbl, rightPortalLbl);

        void SetPortals(int frame)
        {
            var visible = frame is >= 0 and <= 2;
            leftPortalLbl.Visible = visible;
            rightPortalLbl.Visible = visible;
            if (visible)
            {
                leftPortalLbl.Text = portalFrames[frame];
                rightPortalLbl.Text = portalFrames[frame];
                leftPortalLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(leftPortalColors[portalColorIdx % leftPortalColors.Length], bg)));
                rightPortalLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(rightPortalColors[portalColorIdx % rightPortalColors.Length], bg)));
                portalColorIdx++;
            }
        }

        _walkerTimeout = App?.AddTimeout(TimeSpan.FromSeconds(10), () =>
        {
            ballLbl.Visible = true;
            walkerLbl.Visible = true;
            SetNeedsDraw();

            _walkerTimeout = App?.AddTimeout(TimeSpan.FromMilliseconds(150), () =>
            {
                walkerX--;
                runFrame = 1 - runFrame;

                if (ballVel > 0)
                {
                    ballPos -= ballVel;
                    ballVel *= 0.76;
                    if (ballVel < 0.22)
                        ballVel = 0;
                    ballFrame = (ballFrame + 1) % ballFrames.Length;
                }

                var ballX = (int)Math.Round(ballPos);

                if (phase == 0)
                {
                    if (walkerX - ballX <= 1 && ballY == 1)
                    {
                        runFrame = 1;
                        if (ballX - 3 < walkerStart + BarSidePadding + 1)
                        {
                            ballY = 0;
                            ballPos = walkerX - 1;
                            ballVel = 2.6;
                        }
                        else
                        {
                            ballVel = 3.2;
                        }
                    }
                    if (ballY == 1 && ballX <= walkerStart + BarSidePadding + 1)
                        ballY = 0;
                    if (walkerX <= walkerStart + BarSidePadding + 1)
                    {
                        phase = 1;
                        walkerY = 0;
                        walkerX = walkerStart + BarSidePadding - 1;
                    }
                }
                else if (phase == 1)
                {
                    if (walkerX - ballX <= 1 && ballX >= 0)
                    {
                        ballVel = 3.2;
                        runFrame = 1;
                    }
                    if (ballX < 0)
                        ballLbl.Visible = false;
                    if (walkerX <= 0)
                    {
                        phase = 2;
                        ballLbl.Visible = true;
                        ballPos = 121;
                        ballVel = 1.8;
                        walkerX = 120;
                    }
                }
                else
                {
                    ballPos -= 1.0;
                    ballX = (int)Math.Round(ballPos);
                    ballFrame = (ballFrame + 1) % ballFrames.Length;
                    walkerX = Math.Clamp(ballX + 2, walkerEnd, 120);
                    if (ballX <= walkerEnd)
                    {
                        phase = 0;
                        ballY = 1;
                        walkerY = 1;
                        ballPos = walkerEnd - 2;
                        walkerX = walkerEnd;
                        ballVel = 0;
                    }
                }

                if (phase == 1 && ballX <= 12)
                    SetPortals(ballX <= 4 ? 2 : ballX <= 8 ? 1 : 0);
                else if (phase == 2 && ballX >= 109)
                    SetPortals(ballX >= 115 ? 2 : ballX >= 112 ? 1 : 0);
                else
                    SetPortals(-1);

                if (ballY == walkerY && ballX >= walkerX - 1 && ballLbl.Visible)
                    ballPos = Math.Max(0, walkerX - 2);

                ballX = Math.Clamp((int)Math.Round(ballPos), 0, 121);
                walkerLbl.Text = runFrame == 0 ? "🚶" : "🏃";
                walkerLbl.X = Math.Clamp(walkerX, 0, 120);
                walkerLbl.Y = walkerY;
                ballLbl.Text = ballFrames[ballFrame];
                ballLbl.X = ballX;
                ballLbl.Y = ballY;
                SetNeedsDraw();
                return true;
            });
            return false;
        });
    }
}
