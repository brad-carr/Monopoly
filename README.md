# Monopoly (.NET 10 — UK Edition)

A modular, strongly-typed **UK Edition Monopoly** engine, console renderer, human/AI player personas, and evolutionary self-play trainer built in **C# / .NET 10**.

## Architecture

The core rules engine is completely decoupled from UI and player decision-making:

* **`Monopoly.Core`** — pure class library containing:
  * Board, Chance, and Community Chest UK edition data (`src/Monopoly.Core/Data/*.json`)
  * `GameEngine` (turn loop, buying, rent, auctions, trading, houses/hotels, mortgaging/unmortgaging, debt resolution before bankruptcy, Jail, Free Parking pot, classic 10% Income Tax)
  * `IPlayerPersona` abstraction (`AlwaysBuyBot`, `CautiousBot`, `SmartBot`)
  * `IGameRenderer` abstraction (`NoOpRenderer` for fast headless simulations/tests)
  * `GameSnapshotSerializer` (JSON save/load snapshots)
* **`Monopoly.Console`** — interactive console UI & trainer:
  * `BoardConsoleRenderer` — flicker-free ANSI 11×11 board with colored street banners, icons (`🚆`, `⚡`, `💧`, `?`, `📦`), Free Parking pot & tax amounts, right-aligned houses/hotels (`⌂`), and live log saved to `data/training/last_game.log`
  * `HumanConsolePersona` — grouped turn menus, trading proposals, and clear trade offer prompts
  * `Trainer` — parallel evolutionary optimizer (`--train`) and Recursive Self-Improvement (`--rsi`)
* **`Monopoly.Core.Tests`** — xUnit test suite covering rules, mechanics, serialization, and `SmartBot`.

## Quick Start

### Play in the Console
```bash
dotnet run --project src/Monopoly.Console/Monopoly.Console.csproj
```

### Run Tests
```bash
dotnet test Monopoly.slnx
```

### Train `SmartBot`
Train against static bots (`AlwaysBuyBot` & `CautiousBot`):
```bash
dotnet run --project src/Monopoly.Console/Monopoly.Console.csproj -- --train
```

Run Recursive Self-Improvement (challenger vs. 2× previous champion):
```bash
dotnet run --project src/Monopoly.Console/Monopoly.Console.csproj -- --rsi
```

## Project Layout

```text
Monopoly/
├── src/
│   ├── Monopoly.Core/
│   │   ├── Abstractions/       # IPlayerPersona, IGameRenderer, IDiceRoller, actions/events
│   │   ├── Data/               # UK board, Chance, Community Chest JSON + trained bot weights
│   │   ├── Engine/             # GameEngine
│   │   ├── Model/              # Board, Card, PlayerState, GameView, GameRules
│   │   └── Players/            # AlwaysBuyBot, CautiousBot, SmartBot
│   └── Monopoly.Console/
│       ├── BoardConsoleRenderer.cs
│       ├── HumanConsolePersona.cs
│       ├── Trainer.cs
│       └── Program.cs
└── tests/
    └── Monopoly.Core.Tests/
```
