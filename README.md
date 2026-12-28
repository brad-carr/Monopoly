# Monopoly (.NET 10 — UK Edition)

A modular, strongly-typed **UK Edition Monopoly** engine, flicker-free console UI, classic UK AI player personas, invariant-preserving double-entry ledger, and evolutionary self-play trainer built in **C# / .NET 10**.

## Highlights

* **Decoupled Architecture:** pure rules engine (`Monopoly.Core`) completely independent of UI (`IGameRenderer`) and player decision-making (`IPlayerPersona`).
* **State Guardian (`Custodian`) & Pure Ledger (`GameLedger`):** `Custodian` mints every unique `AccountId` (`MintAccount`) and owns the live immutable `GameView` privately (zero mutable state classes) so no other actor can mutate cash, title deeds, houses, hotels, or cards. It delegates invariant checks to the internal pure `GameLedger.TryApply(state, command)` across `AccountType { Player, Bank, FreeParking }` (`AccountId.Bank` holds the classic `£20,580` treasury, `28` title deeds, `32` houses, `12` hotels), returning a `Shortfall` without mutating state when an account cannot honour a command.
* **Structured Event & Ledger Logging:** emits both human-readable `last_game.log` and crash-safe JSONL `last_game.jsonl` via `IGameLogWriter` / `IGameLogReader` / `InMemoryGameLog`. All cash movements are recorded as atomic `TransferCash` ledger entries (including Bank payouts/charges via `AccountId.Bank`), verified by strict replay across 11 full-game checkpoints in `game-1.jsonl`.
* **Rich Console UI (`BoardConsoleRenderer` & `Ansi`):** flicker-free ANSI 11×11 board that auto-fits `Console.WindowHeight` across `PillLayout { Compact, BottomRow, PerimeterL }` on window resize or font zoom (`SIGWINCH` on macOS/Linux, 250 ms polling on Windows), paired with `FormatDice` (side-by-side in `Compact`, stacked vertically otherwise), colored street banners, centered icons (`🚆`, `⚡`, `💧`, `?`, `📦`, tax amounts, Free Parking pot), solid `❶–❻` visitor pills, outline `①–⑥` ownership pills, houses/hotels (`⌂`), superscript Jail status (`J⁰–J³`), center-aligned scoreboard with **Worth** and green/red `⌂` columns, a dynamic recent-events feed (1-line clearance above the legend), and a pinned legend strip. All ANSI control sequences live in `Ansi.cs`.
* **Interactive Console Play (`HumanConsolePersona` & `ConsoleWorkflow`):** interlocking Powerline breadcrumbs (`\uE0B0`, inverted dart lead-in, `level % 2` alternation) across `Turn`, `Buy`, `Auction` (showing `Best bid`), `In Jail`, `Incoming Trade`, `Propose Trade`, `Mortgage`, `Unmortgage`, and `Raise funds`; `new balance: £X` previews on cash-changing options; cursor-based `ConsoleWorkflow.ClearFrom` rewinding with no hardcoded line counts; inline red invalid-choice feedback; live centered red/green trade-flow diagrams with aligned property prices and `paid vs received` `Total:`; and responsive multi-column `ComputeGridLayout` pickers (`↑/↓/←/→` + `Space` + `Enter` + `Esc`) with ANSI-aware alignment, `Sell ⌂` labels, and live `shortfall: £X` / `covered!` status during forced liquidation.
* **Config, Tokens & Table Limits (`GameConfig`):** auto-creates `~/.config/monopoly/config.toml` with `[Description]`-generated documentation on first run. Supports 8 player tokens (`Top Hat`, `Car`, `Boot`, `Dog`, `Thimble`, `Battleship`, `Iron`, `Wheelbarrow`), enforces **2–5 players** (matching compact 2-line card spacing), and runs until a winner is reached (no default turn cap).
* **Evolutionary AI & Self-Play (`Trainer`):** optimize `SmartBotWeights` against static bots (`--train`), via mixed-pool Recursive Self-Improvement (`--rsi` — rotating 4-player table with `Champion`, `Dealmaker`, `Builder`, `AlwaysBuyBot`, and `CautiousBot`), against 3× Dealmakers (`--train-dealmaker`), or run 100-game table benchmarks (`--bench`).

## The Cast (AI Personas)

Each new console game seats **you + 3 randomly selected AI opponents** (with non-colliding first initials). Their true identities are revealed at the end of the game alongside a random victory catchphrase:

| Archetype | Nickname | Style | Example Catchphrase |
|---|---|---|---|
| **The Broker** | **Del-boy** *(Only Fools and Horses)* | Evolved vs. 3× Dealmakers (`smartbot.anti-dealmaker.json`) — fluid deals & heavy blocking (`2.43x`). | *"I told you Rodney, this time next year we'll be millionaires!"* |
| **The Shark** | **Ebenezer Scrooge** *(A Christmas Carol)* | Evolved via RSI self-play (`smartbot.rsi.json`) — ruthless monopoly focus (`4.00x`). | *"Bah, humbug! Now pay up."* |
| **The Dealmaker** | **Fantastic Mr Fox** *(Roald Dahl)* | Bold, high-tempo negotiator (`RiskAppetite: 0.45`, `TradeCashFlexibility: 1.20`). | *"Cuss yeah—what a deal!"* |
| **The Builder** | **Suggs** *(Madness)* | Low build buffer (`£30`) — puts houses down in the middle of every street. | *"Our house, in the middle of our street!"* |
| **The Wildcard** | **Wallace** *(Wallace & Gromit)* | `AlwaysBuyBot` — buys everything with boundless optimism. | *"Cracking win, Gromit!"* |
| **The Hoarder** | **Sméagol** *(The Hobbit / LOTR)* | `CautiousBot` — guards a `£350` cash cushion. | *"My precious! They tried to steal it from us!"* |

## Mechanics & AI Realism

* **Survival Lifeline Trading & "Cry for Help":** bots have a built-in defensive monopoly veto so they won't casually hand an ahead opponent a complete set. When cash-strapped relative to the proposer's actual unmortgaged board rents (hotels vs. base rents), they waive the veto for a cash offer that buys meaningful extra rounds of survival. Conversely, a cash-strapped bot will also **proactively initiate a fire-sale** (*"cry for help"*) — offering a spare unimproved property first to an opponent who would complete a monopoly, or otherwise to the largest rent threat, asking for enough cash to survive ~2 hits around the board.
* **Conserved Assets & Card Return:** `Custodian` and `GameLedger` enforce conservation across cash (`£20,580`), title deeds (`28`), buildings (`32` houses / `12` hotels), and **Get Out of Jail Free** cards. Free Parking is modeled as a passive `AccountType.FreeParking` account (sweeping liquidated tax balances on bankruptcy without special-case math). Exercising a card or going bankrupt to the Bank returns held cards to the bottom of their original Chance or Community Chest deck.
* **Trade Valuation for Static Bots (`BotTradeEvaluator`):** `AlwaysBuyBot` (`0.9×` face value) and `CautiousBot` (`1.2×` face value, respecting `minCashReserve`) evaluate incoming trades using cash + tile prices instead of blindly accepting offers.
* **Hardened Invariants:** verified across 6 rounds of independent zero-context code review (TDD: failing test first, one commit per finding), covering non-negative transfers/prices, hotel downgrade inventory checks, full color-group trade guards, duplicate trade position deduplication, and `PayEachPlayer` bankruptcy stops.
* **Full Ledger Auditability:** every purchase, auction, trade, rent payment, tax, build, house sale, mortgage, unmortgage, card draw/use, and bankruptcy is logged to `last_game.jsonl` and strictly replayed by the golden render tests.

## Console Board Preview

```text
┌──────────┬──────────┬──────────┬──────────┬──────────┬──────────┬──────────┬──────────┬──────────┬──────────┬──────────┐
│ FREE PRK │  Strand  │  Chance  │ Fleet St │Trafalgar │Fenchurch │Leicester │ Coventry │ Water Wk │Piccadlly │ GO JAIL! │
│   £100   │         3│    ?     │          │          │    🚆   3│         1│         3│    💧   2│          │          │
├──────────┼──────────┴──────────┴──────────┴──────────┴──────────┴──────────┴──────────┴──────────┴──────────┼──────────┤
│ Vine St  │ MONOPOLY (UK Edition)  —  Turn 36  [Free Parking: £100]                                          │Regent St │
│          │ ────────────────────────────────────────────────────────                                         │         2│
├──────────┤ ╭───────╮  ╭───────╮                                                                             ├──────────┤
│ Marlboro │ │ ●     │  │ ●   ● │  Charlie rolled 2 + 4 = 6                                                   │Oxford St │
│         1│ │       │  │       │                                                                             │          │
├──────────┤ │     ● │  │ ●   ● │                                                                             ├──────────┤
│Community │ ╰───────╯  ╰───────╯                                                                             │Community │
│    📦    │                                                                                                  │    📦    │
├──────────┤    Player       Cash Status Brn  LB   Pnk  Org  Red  Yel  Grn  DB                                ├──────────┤
│  Bow St  │ 1  Brad       £  769 @38     ·    1    ·    1    ·    1    1    ·                                │ Bond St  │
│          │ 2  Alice      £ 1220 @13     1    1    ·    ·    ·    ·    1    ·                                │         1│
├──────────┤ 3  Charlie    £  511 @ 0 ◄   ·    ·    1    ·    1    1    ·    1                                ├──────────┤
│Marylebne │    Bank       £18080         1    1    2    2    2    1    1    1                                │ Lpool St │
│    🚆   3│                                                                                                  │    🚆    │
└──────────┴──────────┴──────────┴──────────┴──────────┴──────────┴──────────┴──────────┴──────────┴──────────┴──────────┘
```

## Quick Start

### Play in the Console
```bash
dotnet run --project src/Monopoly.Console/Monopoly.Console.csproj
```

### Run Tests
```bash
dotnet test Monopoly.slnx
```

### Training & Benchmark Modes
```bash
# Train SmartBot against static bots (AlwaysBuyBot & CautiousBot)
dotnet run --project src/Monopoly.Console/Monopoly.Console.csproj -- --train

# Run Recursive Self-Improvement (challenger vs. 2x previous champion)
dotnet run --project src/Monopoly.Console/Monopoly.Console.csproj -- --rsi

# Evolve The Broker (Del-boy) against 3x Dealmakers
dotnet run --project src/Monopoly.Console/Monopoly.Console.csproj -- --train-dealmaker

# Run a 100-game 4-player table benchmark
dotnet run --project src/Monopoly.Console/Monopoly.Console.csproj -- --bench
```

## Project Layout

```text
Monopoly/
├── src/
│   ├── Monopoly.Core/
│   │   ├── Abstractions/       # IPlayerPersona, IGameRenderer, IDiceRoller, actions/events
│   │   ├── Data/               # UK board, Chance, Community Chest JSON, GameEventLog, trained weights
│   │   ├── Engine/             # GameEngine (mediator), Custodian (state guardian), GameLedger (pure rulebook)
│   │   ├── Model/              # Board, Card, PlayerState, GameView, GameRules
│   │   └── Players/            # AlwaysBuyBot, CautiousBot, SmartBot (progressive negotiation & LTV)
│   └── Monopoly.Console/
│       ├── Ansi.cs
│       ├── BoardConsoleRenderer.cs
│       ├── ConsoleWorkflow.cs
│       ├── GameConfig.cs
│       ├── HumanConsolePersona.cs
│       ├── Trainer.cs
│       └── Program.cs
└── tests/
    └── Monopoly.Core.Tests/    # Engine, ledger, SmartBot, event-log replay, and golden render tests
```
