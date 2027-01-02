using Monopoly.Core.Model;
using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public sealed class MonopolyTuiApp : Window
{
    private readonly BoardView _boardView;
    private readonly View _statusBar;
    private readonly Label _statusLabel;
    private Action<Terminal.Gui.Input.Key>? _turnKeyHandler;
    private object? _walkerTimeout;
    private Label? _walkerLbl;
    private Label? _ballLbl;

    private void StopWalker()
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
        _statusBar.SetNeedsDraw();
    }

    public int StatsTableBottomY => _boardView.StatsTableBottomY;

    public void SetDimmed(bool dimmed, IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>? highlightedPositions = null)
    {
        if (dimmed)
            StopWalker();
        _boardView.HighlightedPositions = highlightedPositions;
        _boardView.IsDimmed = dimmed;
        _statusBar.SetScheme(null);
        _statusBar.SetNeedsDraw();
    }

    public new Scheme? GetScheme() => MonopolyTheme.CreateDialogScheme();

    public void ApplyTheme(string? name)
    {
        MonopolyTheme.SetCurrent(name);
        MonopolyTheme.Current.ApplyToTerminal();
        if (!MonopolyTheme.Current.UseTerminalDefault)
        {
            SetScheme(new Scheme
            {
                Normal = new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Text, MonopolyTheme.TerminalBg),
                Focus = new Terminal.Gui.Drawing.Attribute(MonopolyTheme.SelectionFg, MonopolyTheme.SelectionBg),
                HotNormal = new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Gold, MonopolyTheme.TerminalBg),
                HotFocus = new Terminal.Gui.Drawing.Attribute(MonopolyTheme.SelectionFg, MonopolyTheme.Gold),
                Disabled = new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Muted, MonopolyTheme.TerminalBg),
            });
        }
        if (_statusBar is not null)
            ShowActionBar("Welcome!", [], () => ConfirmQuit());
        SetNeedsDraw();
    }

    public void ApplyAlignment(string? alignment)
    {
        var centered = string.Equals(alignment, "Centre", StringComparison.OrdinalIgnoreCase)
            || string.Equals(alignment, "Center", StringComparison.OrdinalIgnoreCase);
        _boardView.Width = 122;
        _boardView.Height = 34;
        _boardView.X = centered ? Pos.Center() : 0;
        _boardView.Y = centered ? Pos.Center() : 0;
        _boardView.SetNeedsLayout();
        _statusBar.SetNeedsLayout();
        SetNeedsLayout();
        if (_statusBar is not null)
            ShowActionBar("Welcome!", [], () => ConfirmQuit());
        SetNeedsDraw();
    }

    public MonopolyTuiApp()
    {
        Title = string.Empty;
        BorderStyle = LineStyle.None;
        ApplyTheme(MonopolyTheme.Current.Name);

        _boardView = new BoardView
        {
            X = 0,
            Y = 0,
            Width = 122,
            Height = 34,
        };

        _statusBar = new View
        {
            X = Pos.Left(_boardView),
            Y = Pos.Bottom(_boardView) + 2,
            Width = Dim.Width(_boardView),
            Height = 1,
        };

        _statusLabel = new Label
        {
            X = 0,
            Y = 1,
            Width = Dim.Fill(),
            Height = 1,
            Text = string.Empty,
        };
        _statusBar.Add(_statusLabel);

        KeyDown += (_, e) =>
        {
            if (e.KeyCode is Terminal.Gui.Drivers.KeyCode.Esc or Terminal.Gui.Drivers.KeyCode.L)
            {
                ConfirmQuit();
                e.Handled = true;
                return;
            }
            if (_turnKeyHandler is { } handler)
            {
                handler(e);
                e.Handled = true;
            }
        };

        Add(_boardView, _statusBar);
        ShowActionBar("Welcome!", [], () => ConfirmQuit());
    }

    private const int BarSidePadding = 2;

    public static (int PitStart, int PitEnd) GetPitBounds(int startX) =>
        ActionBarView.GetPitBounds(startX);

    private void AddHalfPipeAndShim(int startX, Color badgeBg, Color barBg, int badgeLen)
    {
        var termBg = MonopolyTheme.EffectiveTerminalBg;
        var (pitStart, pitEnd) = GetPitBounds(startX);
        if (pitStart < pitEnd)
        {
            var leftRamp = new Label { X = pitStart, Y = 1, Width = 1, Height = 1, Text = "◣" };
            leftRamp.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(barBg, termBg)));
            _statusBar.Add(leftRamp);

            if (pitEnd - pitStart - 1 > 0)
            {
                var pitFill = new Label { X = pitStart + 1, Y = 1, Width = pitEnd - pitStart - 1, Height = 1, Text = new string(' ', pitEnd - pitStart - 1) };
                pitFill.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(termBg, termBg)));
                _statusBar.Add(pitFill);
            }

            var rightRamp = new Label { X = pitEnd, Y = 1, Width = 1, Height = 1, Text = "◢" };
            rightRamp.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(barBg, termBg)));
            _statusBar.Add(rightRamp);
        }

        var pillShim = new Label { X = 0, Y = 2, Width = badgeLen, Height = 1, Text = new string('▔', badgeLen) };
        pillShim.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(badgeBg, termBg)));
        var barShim = new Label { X = badgeLen, Y = 2, Width = 122 - badgeLen, Height = 1, Text = new string('▔', 122 - badgeLen) };
        barShim.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(barBg, termBg)));
        _statusBar.Add(pillShim, barShim);
    }

    private void AddQuitHint(Color? bgOverride = null, int y = 0)
    {
        var baseAttr = GetAttributeForRole(VisualRole.Normal);
        var bg = bgOverride ?? baseAttr.Background;
        void AttachQuitClick(Label lbl, Terminal.Gui.Drawing.Attribute normalAttr)
        {
            var hoverAttr = new Terminal.Gui.Drawing.Attribute(MonopolyTheme.SelectionFg, MonopolyTheme.SelectionBg);
            lbl.SetScheme(new Scheme(normalAttr));
            lbl.MouseEnter += (_, _) => lbl.SetScheme(new Scheme(hoverAttr));
            lbl.MouseLeave += (_, _) => lbl.SetScheme(new Scheme(normalAttr));
            lbl.MouseEvent += (_, e) =>
            {
                if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                {
                    e.Handled = true;
                    ConfirmQuit();
                }
            };
        }
        var qLbl = new Label
        {
            X = 113,
            Y = y,
            Width = 3,
            Height = 1,
            Text = "[L]",
        };
        var quitLbl = new Label
        {
            X = 116,
            Y = y,
            Width = 6,
            Height = 1,
            Text = " Leave",
        };
        AttachQuitClick(qLbl, new Terminal.Gui.Drawing.Attribute(MonopolyTheme.ActionBarKeyFg, bg));
        AttachQuitClick(quitLbl, new Terminal.Gui.Drawing.Attribute(Color.White, bg));
        _statusBar.Add(qLbl, quitLbl);
    }

    public Action? OnLeaveGame { get; set; }

    public bool IsObserving { get; set; }

    private void ConfirmQuit()
    {
        if (IsObserving)
        {
            IsObserving = false;
            if (OnLeaveGame is { } leave)
            {
                leave();
                return;
            }
            App?.RequestStop();
            return;
        }
        var dialog = new Dialog
        {
            Title = " Leave Game? ",
            X = 27,
            Y = StatsTableBottomY > 0 ? StatsTableBottomY + 1 : Pos.Center(),
            Width = 44,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 7),
        };
        dialog.SetScheme(GetScheme());

        var lbl = new Label
        {
            X = 1,
            Y = 1,
            Width = Dim.Fill(1),
            Height = 1,
            Text = "Are you sure you want to leave?",
        };
        dialog.Add(lbl);

        var shouldQuit = false;
        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };

        var quitBtn = new Button { Text = "Leave", IsDefault = true };
        quitBtn.Accepting += (_, e) =>
        {
            shouldQuit = true;
            dialog.RequestStop();
            e.Handled = true;
        };

        dialog.AddButton(cancelBtn);
        dialog.AddButton(quitBtn);

        SetDimmed(true);
        try
        {
            App?.Run(dialog);
        }
        finally
        {
            dialog.Dispose();
            SetDimmed(false);
        }

        if (shouldQuit)
        {
            if (OnLeaveGame is not null)
                OnLeaveGame();
            else
                App?.RequestStop(this);
        }
    }

    public void ShowTurnBar(
        GameView view,
        IReadOnlyList<Monopoly.Core.Abstractions.GameAction> actions,
        Action<Monopoly.Core.Abstractions.GameAction> onSelected,
        Action<IReadOnlyList<Monopoly.Core.Abstractions.GameAction>>? onBatchSelected = null)
    {
        _statusBar.RemoveAll();
        var x = 0;
        var baseAttr = GetAttributeForRole(VisualRole.Normal);
        var bg = baseAttr.Background;

        void AddSeg(string text, Color fg, Color segBg, Action? onClick = null)
        {
            var lbl = new Label
            {
                X = x,
                Y = 1,
                Width = text.Length,
                Height = 1,
                Text = text,
            };
            var normalScheme = new Scheme(new Terminal.Gui.Drawing.Attribute(fg, segBg));
            lbl.SetScheme(normalScheme);
            if (onClick is not null)
            {
                var hoverScheme = new Scheme(new Terminal.Gui.Drawing.Attribute(MonopolyTheme.SelectionFg, MonopolyTheme.SelectionBg));
                lbl.MouseEnter += (_, _) => lbl.SetScheme(hoverScheme);
                lbl.MouseLeave += (_, _) => lbl.SetScheme(normalScheme);
                lbl.MouseEvent += (_, e) =>
                {
                    if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                    {
                        e.Handled = true;
                        onClick();
                    }
                };
            }
            _statusBar.Add(lbl);
            x += text.Length;
        }

        // Powerline-style subtle slate bar matching the inactive breadcrumb pill (#313244)
        var barBg = MonopolyTheme.ActionBarBg;
        var barFill = new Label
        {
            X = 0,
            Y = 1,
            Width = 122,
            Height = 1,
            Text = new string(' ', 122),
        };
        barFill.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, barBg)));
        _statusBar.Add(barFill);

        var badgeBg = MonopolyTheme.ActionBarBadgeBg;
        var badgeFg = MonopolyTheme.ActionBarBadgeFg;
        AddSeg(" Your Turn ", badgeFg, badgeBg);
        AddSeg("", badgeBg, barBg);
        AddSeg(" ", Color.Gray, barBg);

        var hasBuild = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.BuildHouse);
        var hasSell = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.SellHouse);
        var hasMortgage = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.MortgageProperty);
        var hasUnmortgage = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.UnmortgageProperty);
        var opponents = view.Players
            .Where(p => p.Type == AccountType.Player && !p.IsBankrupt && p.Id != view.CurrentPlayerId)
            .ToList();
        var hasTrade = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.ProposeTrade) || opponents.Count > 0;
        var endAction = actions.OfType<Monopoly.Core.Abstractions.GameAction.EndTurnManagement>().FirstOrDefault();

        void AddKey(string key, string label, Terminal.Gui.Drivers.KeyCode keyCode)
        {
            void Fire() => _turnKeyHandler?.Invoke(new Terminal.Gui.Input.Key(keyCode));
            AddSeg($"[{key}]", MonopolyTheme.ActionBarKeyFg, barBg, Fire);
            AddSeg($" {label}  ", MonopolyTheme.Text, barBg, Fire);
        }

        if (hasBuild) AddKey("B", "Build", Terminal.Gui.Drivers.KeyCode.B);
        if (hasSell || hasMortgage) AddKey("F", "Raise Funds", Terminal.Gui.Drivers.KeyCode.F);
        if (hasUnmortgage) AddKey("U", "Unmortgage", Terminal.Gui.Drivers.KeyCode.U);
        if (hasTrade) AddKey("T", "Trade", Terminal.Gui.Drivers.KeyCode.T);
        AddKey("Enter", "End Turn", Terminal.Gui.Drivers.KeyCode.Enter);
        AddHalfPipeAndShim(x, badgeBg, barBg, " Your Turn ".Length);

        void ShowPicker(string title, IReadOnlyList<Monopoly.Core.Abstractions.GameAction> choices)
        {
            SetDimmed(true);
            var picker = TuiDialogs.CreateActionPickerDialog(
                title,
                view,
                choices,
                chosen =>
                {
                    ClearTurnBar();
                    onSelected(chosen);
                },
                GetScheme(),
                _boardView.StatsTableBottomY);
            try
            {
                App?.Run(picker);
            }
            finally
            {
                picker.Dispose();
                SetDimmed(false);
            }
        }

        _turnKeyHandler = key =>
        {
            var k = key.KeyCode;
            if (k == Terminal.Gui.Drivers.KeyCode.Enter && endAction is not null)
            {
                ClearTurnBar();
                onSelected(endAction);
            }
            else if (k == Terminal.Gui.Drivers.KeyCode.B && hasBuild)
            {
                SetDimmed(true);
                var buildChoices = actions.OfType<Monopoly.Core.Abstractions.GameAction.BuildHouse>().ToList();
                var dlg = TuiDialogs.CreateBuildHousesDialog(
                    view,
                    buildChoices,
                    chosen =>
                    {
                        ClearTurnBar();
                        onSelected(chosen);
                    },
                    GetScheme(),
                    _boardView.StatsTableBottomY,
                    onBatchSelected: batch =>
                    {
                        ClearTurnBar();
                        if (onBatchSelected is not null)
                            onBatchSelected(batch);
                        else
                            onSelected(batch[0]);
                    });
                try
                {
                    App?.Run(dlg);
                }
                finally
                {
                    dlg.Dispose();
                    SetDimmed(false);
                }
            }
            else if (k == Terminal.Gui.Drivers.KeyCode.F && (hasSell || hasMortgage))
            {
                SetDimmed(true);
                var raiseChoices = actions
                    .Where(a => a is Monopoly.Core.Abstractions.GameAction.SellHouse or Monopoly.Core.Abstractions.GameAction.MortgageProperty)
                    .ToList();
                var (dlg, _) = TuiDialogs.CreateRaiseFundsDialog(
                    view,
                    raiseChoices,
                    chosen =>
                    {
                        ClearTurnBar();
                        onSelected(chosen);
                    },
                    GetScheme(),
                    _boardView.StatsTableBottomY,
                    onBatchSelected: batch =>
                    {
                        ClearTurnBar();
                        if (onBatchSelected is not null)
                            onBatchSelected(batch);
                        else
                            onSelected(batch[0]);
                    });
                try
                {
                    App?.Run(dlg);
                }
                finally
                {
                    dlg.Dispose();
                    SetDimmed(false);
                }
            }
            else if (k == Terminal.Gui.Drivers.KeyCode.U && hasUnmortgage)
            {
                SetDimmed(true);
                var unmortgageChoices = actions.OfType<Monopoly.Core.Abstractions.GameAction.UnmortgageProperty>().ToList();
                var dlg = TuiDialogs.CreateUnmortgageDialog(
                    view,
                    unmortgageChoices,
                    chosen =>
                    {
                        ClearTurnBar();
                        onSelected(chosen);
                    },
                    GetScheme(),
                    _boardView.StatsTableBottomY,
                    onBatchSelected: batch =>
                    {
                        ClearTurnBar();
                        if (onBatchSelected is not null)
                            onBatchSelected(batch);
                        else
                            onSelected(batch[0]);
                    });
                try
                {
                    App?.Run(dlg);
                }
                finally
                {
                    dlg.Dispose();
                    SetDimmed(false);
                }
            }
            else if (k == Terminal.Gui.Drivers.KeyCode.T && hasTrade)
            {
                ClearTurnBar();
                var tradeSeed = actions.OfType<Monopoly.Core.Abstractions.GameAction.ProposeTrade>().FirstOrDefault()
                    ?? new Monopoly.Core.Abstractions.GameAction.ProposeTrade(opponents[0].Id, 0, 0, [], []);
                onSelected(tradeSeed);
            }
        };

        _statusBar.Height = 3;
        _statusBar.Y = Pos.Bottom(_boardView);
        _statusBar.SetNeedsLayout();
        _statusBar.SetNeedsDraw();
        AddQuitHint(barBg, y: 1);

        StopWalker();
        var walkerStart = x - 2; // flush against the 'n' in "End Turn" (skipping the 2 trailing spaces)
        var walkerEnd = 109; // 1 cell clearance before [Q] Quit at column 114
        if (walkerStart + 4 < walkerEnd)
        {
            string[] ballFrames = ["◴", "◵", "◶", "◷"]; // quarter-circle roll counter-clockwise to the left
            var walkerX = walkerEnd;
            var walkerY = 1;
            var ballPos = (double)(walkerEnd - 2);
            var ballY = 1;
            var ballVel = 0.0;
            var ballFrame = 0;
            var runFrame = 0;
            var phase = 0; // 0 = main line (y=1), 1 = jumped onto top of bar (y=0), 2 = rolling over [Q] Quit (y=0, x=121..111)

            var ballLbl = new Label
            {
                X = (int)Math.Round(ballPos),
                Y = 1,
                Width = 1,
                Height = 1,
                Text = ballFrames[0],
                Visible = false,
            };
            ballLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.Gray, bg)));
            _statusBar.Add(ballLbl);
            _ballLbl = ballLbl;

            var walkerLbl = new Label
            {
                X = walkerX,
                Y = 1,
                Width = 2,
                Height = 1,
                Text = "🚶",
                Visible = false,
            };
            walkerLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, bg)));
            _statusBar.Add(walkerLbl);
            _walkerLbl = walkerLbl;

            string[] portalFrames = ["·", "o", "O"];
            var leftPortalLbl = new Label { X = 0, Y = 0, Width = 1, Height = 1, Text = "·", Visible = false };
            leftPortalLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.BrightCyan, bg)));
            var rightPortalLbl = new Label { X = 120, Y = 0, Width = 1, Height = 1, Text = "·", Visible = false };
            rightPortalLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Gold, bg)));
            _statusBar.Add(leftPortalLbl, rightPortalLbl);

            Color[] leftPortalColors = [Color.BrightCyan, Color.BrightBlue, Color.BrightMagenta];
            Color[] rightPortalColors = [MonopolyTheme.Gold, Color.BrightYellow, Color.BrightRed];
            var portalColorIdx = 0;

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

            void UpdateSchemes(Color ballBg, Color runnerBg)
            {
                ballLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.Gray, bg)));
                walkerLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, bg)));
            }

            _walkerTimeout = App?.AddTimeout(TimeSpan.FromSeconds(10), () =>
            {
                ballLbl.Visible = true;
                walkerLbl.Visible = true;
                _statusBar.SetNeedsDraw();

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
                        if (ballX - 3 < walkerStart)
                        {
                            // Chip the ball immediately onto the top of the action bar
                            ballY = 0;
                            ballPos = walkerX - 1;
                            ballVel = 2.6;
                            ballLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.Gray, bg)));
                        }
                        else
                        {
                            ballVel = 3.2;
                        }
                    }
                    if (ballY == 1 && ballX <= walkerStart + BarSidePadding + 1)
                    {
                        // Guard: ball can never roll through "End Turn" text
                        ballY = 0;
                        ballLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.Gray, bg)));
                    }
                    if (walkerX <= walkerStart + BarSidePadding + 1)
                    {
                        // Runner jumps up right before the left half-pipe ramp
                        phase = 1;
                        walkerY = 0;
                        walkerX = walkerStart + BarSidePadding - 1;
                        walkerLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, bg)));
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
                        // Both have entered the left portal — emerge from the right portal
                        phase = 2;
                        ballLbl.Visible = true;
                        ballPos = 121;
                        ballVel = 1.8;
                        walkerX = 120;
                    }
                }
                else
                {
                    // Constant roll over [Q] Quit so the ball never stalls
                    ballPos -= 1.0;
                    ballX = (int)Math.Round(ballPos);
                    ballFrame = (ballFrame + 1) % ballFrames.Length;
                    walkerX = Math.Clamp(ballX + 2, walkerEnd, 120);
                    if (ballX <= walkerEnd)
                    {
                        // Drop back onto the main line
                        phase = 0;
                        ballY = 1;
                        walkerY = 1;
                        ballPos = walkerEnd - 2;
                        walkerX = walkerEnd;
                        ballVel = 0;
                        UpdateSchemes(barBg, barBg);
                    }
                }

                // Drive Portal open/close animation around the wraparound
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
                _statusBar.SetNeedsDraw();
                return true;
                });

                return false;
            });
        }
    }

    public void ShowGameOverBar(Action onNewGame, Action onQuit) =>
        ShowActionBar(" Game Over ", [(Terminal.Gui.Drivers.KeyCode.N, "N", "New Game", onNewGame)], onQuit);

    public void ShowActionBar(
        string badgeText,
        IReadOnlyList<(Terminal.Gui.Drivers.KeyCode Key, string KeyLabel, string Label, Action Handler)> options,
        Action? onQuit = null)
    {
        StopWalker();
        _statusBar.RemoveAll();
        var x = 0;
        var barBg = MonopolyTheme.ActionBarBg;
        var badgeBg = MonopolyTheme.ActionBarBadgeBg;
        var badgeFg = MonopolyTheme.ActionBarBadgeFg;

        var barFill = new Label
        {
            X = 0,
            Y = 1,
            Width = 122,
            Height = 1,
            Text = new string(' ', 122),
        };
        barFill.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, barBg)));
        _statusBar.Add(barFill);

        void AddSeg(string text, Color fg, Color segBg, Action? onClick = null)
        {
            var lbl = new Label
            {
                X = x,
                Y = 1,
                Width = text.Length,
                Height = 1,
                Text = text,
            };
            var normalScheme = new Scheme(new Terminal.Gui.Drawing.Attribute(fg, segBg));
            lbl.SetScheme(normalScheme);
            if (onClick is not null)
            {
                var hoverScheme = new Scheme(new Terminal.Gui.Drawing.Attribute(MonopolyTheme.SelectionFg, MonopolyTheme.SelectionBg));
                lbl.MouseEnter += (_, _) => lbl.SetScheme(hoverScheme);
                lbl.MouseLeave += (_, _) => lbl.SetScheme(normalScheme);
                lbl.MouseEvent += (_, e) =>
                {
                    if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                    {
                        e.Handled = true;
                        onClick();
                    }
                };
            }
            _statusBar.Add(lbl);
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

        AddHalfPipeAndShim(x, badgeBg, barBg, badgeText.Length);

        _turnKeyHandler = key =>
        {
            var k = key.KeyCode;
            foreach (var (optKey, _, _, handler) in options)
            {
                if (k == optKey)
                {
                    ClearTurnBar();
                    handler();
                    return;
                }
            }
            if (k == Terminal.Gui.Drivers.KeyCode.L && onQuit is not null)
            {
                ClearTurnBar();
                onQuit();
            }
        };

        _statusBar.Height = 3;
        _statusBar.Y = Pos.Bottom(_boardView);
        _statusBar.SetNeedsLayout();
        _statusBar.SetNeedsDraw();
        AddQuitHint(barBg, y: 1);

        var bg = GetAttributeForRole(VisualRole.Normal).Background;
        var walkerStart = x - 2;
        var walkerEnd = 109;
        if (walkerStart + 4 < walkerEnd)
        {
            string[] ballFrames = ["◴", "◵", "◶", "◷"];
            var walkerX = walkerEnd;
            var walkerY = 1;
            var ballPos = (double)(walkerEnd - 2);
            var ballY = 1;
            var ballVel = 0.0;
            var ballFrame = 0;
            var runFrame = 0;
            var phase = 0;

            var ballLbl = new Label { X = (int)Math.Round(ballPos), Y = 1, Width = 1, Height = 1, Text = ballFrames[0], Visible = false };
            ballLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.Gray, bg)));
            _statusBar.Add(ballLbl);
            _ballLbl = ballLbl;

            var walkerLbl = new Label { X = walkerX, Y = 1, Width = 2, Height = 1, Text = "🚶", Visible = false };
            walkerLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, bg)));
            _statusBar.Add(walkerLbl);
            _walkerLbl = walkerLbl;

            string[] portalFrames = ["·", "o", "O"];
            var leftPortalLbl = new Label { X = 0, Y = 0, Width = 1, Height = 1, Text = "·", Visible = false };
            leftPortalLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.BrightCyan, bg)));
            var rightPortalLbl = new Label { X = 120, Y = 0, Width = 1, Height = 1, Text = "·", Visible = false };
            rightPortalLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Gold, bg)));
            _statusBar.Add(leftPortalLbl, rightPortalLbl);

            Color[] leftPortalColors = [Color.BrightCyan, Color.BrightBlue, Color.BrightMagenta];
            Color[] rightPortalColors = [MonopolyTheme.Gold, Color.BrightYellow, Color.BrightRed];
            var portalColorIdx = 0;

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

            void UpdateSchemes(Color bBg, Color rBg)
            {
                ballLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.Gray, bg)));
                walkerLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, bg)));
            }

            _walkerTimeout = App?.AddTimeout(TimeSpan.FromSeconds(10), () =>
            {
                ballLbl.Visible = true;
                walkerLbl.Visible = true;
                _statusBar.SetNeedsDraw();

                _walkerTimeout = App?.AddTimeout(TimeSpan.FromMilliseconds(150), () =>
                {
                    walkerX--;
                    runFrame = 1 - runFrame;
                    if (ballVel > 0)
                    {
                        ballPos -= ballVel;
                        ballVel *= 0.76;
                        if (ballVel < 0.22) ballVel = 0;
                        ballFrame = (ballFrame + 1) % ballFrames.Length;
                    }
                    var ballX = (int)Math.Round(ballPos);
                    if (phase == 0)
                    {
                        if (walkerX - ballX <= 1 && ballY == 1)
                        {
                            runFrame = 1;
                            if (ballX - 3 < walkerStart)
                            {
                                ballY = 0;
                                ballPos = walkerX - 1;
                                ballVel = 2.6;
                                ballLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.Gray, bg)));
                            }
                            else ballVel = 3.2;
                        }
                        if (ballY == 1 && ballX <= walkerStart + BarSidePadding + 1)
                        {
                            ballY = 0;
                            ballLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.Gray, bg)));
                        }
                        if (walkerX <= walkerStart)
                        {
                            phase = 1;
                            walkerY = 0;
                            walkerX = walkerStart - 1;
                            walkerLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, bg)));
                        }
                    }
                    else if (phase == 1)
                    {
                        if (walkerX - ballX <= 1 && ballX >= 0) { ballVel = 3.2; runFrame = 1; }
                        if (ballX < 0) { phase = 2; ballPos = 121; ballVel = 1.8; walkerX = 120; }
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
                            UpdateSchemes(barBg, barBg);
                        }
                    }
                    // Drive Portal open/close animation around the wraparound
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
                    _statusBar.SetNeedsDraw();
                    return true;
                });
                return false;
            });
        }
    }

    public void ClearTurnBar()
    {
        ShowActionBar(" Playing ", [], () => ConfirmQuit());
    }

    private static readonly string GameLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".local", "state", "monopoly", "game.log");

    public void ResetState()
    {
        _boardView.Reset();
        ShowActionBar("Welcome!", [], () => ConfirmQuit());
    }

    public void SetDiceSpinState((BoardView.DieSpinFrame D1, BoardView.DieSpinFrame D2)? state) =>
        _boardView.DiceSpinState = state;

    private object? _countdownTimerToken;

    public void SetPendingActivity(string? text, DateTimeOffset? expiresAt = null)
    {
        _boardView.SetPendingActivity(text, expiresAt);
        SetNeedsDraw();
        if (_boardView.HasActiveCountdown && _countdownTimerToken is null && App is { } a)
        {
            _countdownTimerToken = a.AddTimeout(TimeSpan.FromSeconds(1), () =>
            {
                if (!_boardView.HasActiveCountdown)
                {
                    _countdownTimerToken = null;
                    return false;
                }
                _boardView.SetNeedsDraw();
                return true;
            });
        }
    }

    public void UpdateState(GameView view, string? eventLine, (int D1, int D2, bool IsDouble, string Roller)? dice)
    {
        if (!string.IsNullOrWhiteSpace(eventLine))
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(GameLogPath)!);
                File.AppendAllText(GameLogPath, $"[{DateTime.Now:HH:mm:ss} T{view.TurnNumber}] {eventLine}{Environment.NewLine}");
            }
            catch (IOException)
            {
                // Never interrupt gameplay if logging fails
            }
        }
        _boardView.UpdateState(view, eventLine, dice);
    }
}
