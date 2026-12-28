using System.Text.Json;
using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;
using Monopoly.Core.Players;

namespace Monopoly.ConsoleApp;

public static class Trainer
{
    public static async Task RunAsync(
        int populationSize = 12,
        int gamesPerCandidate = 40,
        int maxGenerations = 20,
        int patience = 4,
        int maxTurns = 300)
    {
        var rng = new Random(12345);
        var board = UkEditionLoader.LoadBoard();
        var chanceCards = UkEditionLoader.LoadChanceCards();
        var chestCards = UkEditionLoader.LoadCommunityChestCards();

        var logDir = Path.Combine(Directory.GetCurrentDirectory(), "data", "training");
        Directory.CreateDirectory(logDir);
        var logPath = Path.Combine(logDir, "training_log.jsonl");

        var bestModelDir = Path.Combine(Directory.GetCurrentDirectory(), "src", "Monopoly.Core", "Data", "personas");
        Directory.CreateDirectory(bestModelDir);
        var bestModelPath = Path.Combine(bestModelDir, "smartbot.best.json");

        Console.WriteLine($"=== SmartBot Evolutionary Trainer ===");
        Console.WriteLine($"Population: {populationSize} | Games/candidate: {gamesPerCandidate} | Max gens: {maxGenerations} | Patience: {patience}");
        Console.WriteLine($"Training log: {logPath}");
        Console.WriteLine($"Best model:   {bestModelPath}\n");

        var baseWeights = new SmartBotWeights();
        var population = new List<SmartBotWeights> { baseWeights };
        for (var i = 1; i < populationSize; i++)
        {
            population.Add(baseWeights.Mutate(rng, strength: 0.4));
        }

        var bestWinRate = -1.0;
        var bestWeights = baseWeights;
        var stagnantGens = 0;

        for (var gen = 1; gen <= maxGenerations; gen++)
        {
            var results = new (SmartBotWeights Weights, double WinRate)[population.Count];

            Parallel.For(0, population.Count, i =>
            {
                var candidate = population[i];
                var localRng = new Random((gen * 1000) + i);
                var wins = 0;

                for (var g = 0; g < gamesPerCandidate; g++)
                {
                    var engine = new GameEngine(
                        board,
                        new Deck(DeckType.Chance, chanceCards, localRng),
                        new Deck(DeckType.CommunityChest, chestCards, localRng),
                        [
                            new SmartBot("SmartBot", "Battleship", candidate),
                            new AlwaysBuyBot("Alice", "Top Hat"),
                            new CautiousBot("Charlie", "Car", minCashReserve: 250)
                        ],
                        new RandomDiceRoller(localRng),
                        NoOpRenderer.Instance);

                    var winnerId = engine.RunAsync(maxTurns).GetAwaiter().GetResult();
                    if (engine.CreateView().GetPlayer(winnerId).Name == "SmartBot")
                    {
                        wins++;
                    }
                }

                results[i] = (candidate, (double)wins / gamesPerCandidate);
            });

            var ranked = results.OrderByDescending(r => r.WinRate).ToList();
            var genBest = ranked[0];
            var avgWinRate = ranked.Average(r => r.WinRate);

            var logEntry = new
            {
                generation = gen,
                bestWinRate = Math.Round(genBest.WinRate, 4),
                avgWinRate = Math.Round(avgWinRate, 4),
                bestWeights = genBest.Weights
            };
            await File.AppendAllTextAsync(logPath, JsonSerializer.Serialize(logEntry) + Environment.NewLine);

            Console.WriteLine($"Gen {gen,2}: best = {genBest.WinRate:P1}, avg = {avgWinRate:P1} | reserve={genBest.Weights.MinCashReserve:F0}, monopoly={genBest.Weights.CompleteMonopolyBonus:F2}x, block={genBest.Weights.BlockMonopolyBonus:F2}x, bid={genBest.Weights.MaxAuctionBidRatio:F2}x");

            if (genBest.WinRate > bestWinRate + 0.005)
            {
                bestWinRate = genBest.WinRate;
                bestWeights = genBest.Weights;
                stagnantGens = 0;
                await File.WriteAllTextAsync(bestModelPath, bestWeights.ToJson());
            }
            else
            {
                stagnantGens++;
                if (stagnantGens >= patience)
                {
                    Console.WriteLine($"\nConverged after {gen} generations (no improvement for {patience} gens).");
                    break;
                }
            }

            // Elitism + mutation for next generation
            var elites = ranked.Take(Math.Max(2, populationSize / 3)).Select(r => r.Weights).ToList();
            var nextPop = new List<SmartBotWeights>(elites);
            while (nextPop.Count < populationSize)
            {
                var parent = elites[rng.Next(elites.Count)];
                var strength = Math.Max(0.1, 0.35 - (gen * 0.015));
                nextPop.Add(parent.Mutate(rng, strength));
            }
            population = nextPop;
        }

        Console.WriteLine($"\nBest SmartBot win rate vs AlwaysBuyBot & CautiousBot: {bestWinRate:P1}");
        Console.WriteLine($"Saved optimal weights to {bestModelPath}");
        Console.WriteLine(bestWeights.ToJson());
    }

    public static async Task RunSelfPlayRsiAsync(
        int rsiRounds = 5,
        int populationSize = 12,
        int gamesPerCandidate = 60,
        int maxGenerationsPerRound = 12,
        int patience = 3,
        int maxTurns = 300)
    {
        var rng = new Random(54321);
        var board = UkEditionLoader.LoadBoard();
        var chanceCards = UkEditionLoader.LoadChanceCards();
        var chestCards = UkEditionLoader.LoadCommunityChestCards();

        var logDir = Path.Combine(Directory.GetCurrentDirectory(), "data", "training");
        Directory.CreateDirectory(logDir);
        var logPath = Path.Combine(logDir, "rsi_log.jsonl");

        var modelDir = Path.Combine(Directory.GetCurrentDirectory(), "src", "Monopoly.Core", "Data", "personas");
        Directory.CreateDirectory(modelDir);
        var bestModelPath = Path.Combine(modelDir, "smartbot.best.json");
        var ultimateModelPath = Path.Combine(modelDir, "smartbot.rsi.json");

        var champion = File.Exists(bestModelPath)
            ? SmartBotWeights.FromJson(await File.ReadAllTextAsync(bestModelPath))
            : new SmartBotWeights();

        Console.WriteLine("=== SmartBot Recursive Self-Improvement (RSI) ===");
        Console.WriteLine($"Rounds: {rsiRounds} | Pop: {populationSize} | Games/cand: {gamesPerCandidate} | Max gens/round: {maxGenerationsPerRound}");
        Console.WriteLine($"Starting champion: reserve={champion.MinCashReserve:F0}, buy={champion.BuyValueMultiplier:F2}x, monopoly={champion.CompleteMonopolyBonus:F2}x, block={champion.BlockMonopolyBonus:F2}x, bid={champion.MaxAuctionBidRatio:F2}x, buildBuf={champion.BuildCashBuffer:F0}, jailExit={champion.JailExitCashThreshold:F0}\n");

        var dealmakerWeights = new SmartBotWeights(
            MinCashReserve: 120,
            BuyValueMultiplier: 1.1,
            CompleteMonopolyBonus: 2.2,
            BlockMonopolyBonus: 1.3,
            MaxAuctionBidRatio: 1.0,
            BuildCashBuffer: 150,
            JailExitCashThreshold: 350,
            TradeFairnessRatio: 0.85,
            TradeCashFlexibility: 1.2,
            TradeMonopolyMultiplier: 2.0,
            RiskAppetite: 0.45);
        var builderWeights = new SmartBotWeights(
            MinCashReserve: 60,
            BuyValueMultiplier: 1.2,
            CompleteMonopolyBonus: 3.0,
            BlockMonopolyBonus: 1.4,
            MaxAuctionBidRatio: 0.95,
            BuildCashBuffer: 30,
            JailExitCashThreshold: 300,
            TradeFairnessRatio: 0.95,
            TradeCashFlexibility: 0.85,
            TradeMonopolyMultiplier: 2.5,
            RiskAppetite: 0.25);

        for (var round = 1; round <= rsiRounds; round++)
        {
            Console.WriteLine($"--- RSI Round {round} (challenger vs Champion + mixed pool) ---");

            var population = new List<SmartBotWeights> { champion };
            for (var i = 1; i < populationSize; i++)
            {
                population.Add(champion.Mutate(rng, strength: 0.4));
            }

            var roundBest = champion;
            var roundBestWinRate = 0.0;
            var stagnant = 0;

            for (var gen = 1; gen <= maxGenerationsPerRound; gen++)
            {
                var results = new (SmartBotWeights Weights, double WinRate)[population.Count];

                Parallel.For(0, population.Count, i =>
                {
                    var candidate = population[i];
                    var localRng = new Random((round * 100000) + (gen * 1000) + i);
                    var wins = 0;

                    for (var g = 0; g < gamesPerCandidate; g++)
                    {
                        var pool = new Func<IPlayerPersona>[]
                        {
                            () => new SmartBot("Dealmaker", "Dog", dealmakerWeights),
                            () => new SmartBot("Builder", "Thimble", builderWeights),
                            () => new AlwaysBuyBot("Wildcard", "Car"),
                            () => new CautiousBot("Hoarder", "Wheelbarrow", minCashReserve: 350),
                        };
                        var opp1 = pool[g % pool.Length]();
                        var opp2 = pool[(g + 1) % pool.Length]();
                        var seats = new List<IPlayerPersona>
                        {
                            new SmartBot("Challenger", "Battleship", candidate),
                            new SmartBot("Champ", "Top Hat", champion),
                            opp1,
                            opp2
                        };
                        var shift = g % seats.Count;
                        var rotated = seats.Skip(shift).Concat(seats.Take(shift)).ToList();

                        var engine = new GameEngine(
                            board,
                            new Deck(DeckType.Chance, chanceCards, localRng),
                            new Deck(DeckType.CommunityChest, chestCards, localRng),
                            rotated,
                            new RandomDiceRoller(localRng),
                            NoOpRenderer.Instance);

                        var winnerId = engine.RunAsync(maxTurns).GetAwaiter().GetResult();
                        if (engine.CreateView().GetPlayer(winnerId).Name == "Challenger")
                        {
                            wins++;
                        }
                    }

                    results[i] = (candidate, (double)wins / gamesPerCandidate);
                });

                var ranked = results.OrderByDescending(r => r.WinRate).ToList();
                var genBest = ranked[0];
                var avgWinRate = ranked.Average(r => r.WinRate);

                var logEntry = new
                {
                    rsiRound = round,
                    generation = gen,
                    bestWinRate = Math.Round(genBest.WinRate, 4),
                    avgWinRate = Math.Round(avgWinRate, 4),
                    bestWeights = genBest.Weights
                };
                await File.AppendAllTextAsync(logPath, JsonSerializer.Serialize(logEntry) + Environment.NewLine);

                Console.WriteLine($"  Gen {gen,2}: best={genBest.WinRate:P1}, avg={avgWinRate:P1} | reserve={genBest.Weights.MinCashReserve:F0}, buy={genBest.Weights.BuyValueMultiplier:F2}x, monopoly={genBest.Weights.CompleteMonopolyBonus:F2}x, block={genBest.Weights.BlockMonopolyBonus:F2}x, bid={genBest.Weights.MaxAuctionBidRatio:F2}x");

                if (genBest.WinRate > roundBestWinRate + 0.005)
                {
                    roundBestWinRate = genBest.WinRate;
                    roundBest = genBest.Weights;
                    stagnant = 0;
                }
                else
                {
                    stagnant++;
                    if (stagnant >= patience)
                    {
                        break;
                    }
                }

                var elites = ranked.Take(Math.Max(2, populationSize / 3)).Select(r => r.Weights).ToList();
                var nextPop = new List<SmartBotWeights>(elites);
                while (nextPop.Count < populationSize)
                {
                    var parent = elites[rng.Next(elites.Count)];
                    var strength = Math.Max(0.08, 0.30 - (gen * 0.02));
                    nextPop.Add(parent.Mutate(rng, strength));
                }
                population = nextPop;
            }

            if (roundBestWinRate > 0.36)
            {
                champion = roundBest;
                await File.WriteAllTextAsync(ultimateModelPath, champion.ToJson());
                Console.WriteLine($"  => PROMOTED new champion (win rate vs 2x prev champ: {roundBestWinRate:P1})\n");
            }
            else
            {
                Console.WriteLine($"  => Converged! No challenger decisively beat 2x champion (best: {roundBestWinRate:P1}).\n");
                break;
            }
        }

        await File.WriteAllTextAsync(ultimateModelPath, champion.ToJson());
        Console.WriteLine($"=== Ultimate SmartBot saved to {ultimateModelPath} ===");
        Console.WriteLine(champion.ToJson());
    }

    public static void RunTableBenchmark(int games = 100, int maxTurns = 500)
    {
        var board = UkEditionLoader.LoadBoard();
        var chanceCards = UkEditionLoader.LoadChanceCards();
        var chestCards = UkEditionLoader.LoadCommunityChestCards();

        var rsiPath = Path.Combine(Directory.GetCurrentDirectory(), "src", "Monopoly.Core", "Data", "personas", "smartbot.rsi.json");
        var sharkWeights = File.Exists(rsiPath)
            ? SmartBotWeights.FromJson(File.ReadAllText(rsiPath))
            : new SmartBotWeights();

        var dealmakerWeights = new SmartBotWeights(
            MinCashReserve: 120,
            BuyValueMultiplier: 1.1,
            CompleteMonopolyBonus: 2.2,
            BlockMonopolyBonus: 1.3,
            MaxAuctionBidRatio: 1.0,
            BuildCashBuffer: 150,
            JailExitCashThreshold: 350,
            TradeFairnessRatio: 0.85,
            TradeCashFlexibility: 1.2,
            TradeMonopolyMultiplier: 2.0,
            RiskAppetite: 0.45);

        var wins = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
        var totalTurns = 0;

        Parallel.For(0, games, g =>
        {
            var rng = new Random(90000 + g);
            var engine = new GameEngine(
                board,
                new Deck(DeckType.Chance, chanceCards, rng),
                new Deck(DeckType.CommunityChest, chestCards, rng),
                [
                    new SmartBot("Shark (RSI)", "Top Hat", sharkWeights),
                    new SmartBot("Dealmaker", "Car", dealmakerWeights),
                    new AlwaysBuyBot("Wildcard", "Boot"),
                    new CautiousBot("Hoarder", "Ship", minCashReserve: 350)
                ],
                new RandomDiceRoller(rng),
                NoOpRenderer.Instance);

            var winnerId = engine.RunAsync(maxTurns).GetAwaiter().GetResult();
            var view = engine.CreateView();
            var winnerName = view.GetPlayer(winnerId).Name;
            wins.AddOrUpdate(winnerName, 1, (_, c) => c + 1);
            Interlocked.Add(ref totalTurns, view.TurnNumber);
        });

        Console.WriteLine($"=== 4-Player Table Benchmark ({games} games, avg {(double)totalTurns / games:F1} turns) ===");
        foreach (var kv in wins.OrderByDescending(k => k.Value))
        {
            Console.WriteLine($"  {kv.Key,-14} {kv.Value,3} wins ({(double)kv.Value / games:P1})");
        }
    }

    public static async Task RunVsDealmakersAsync(
        int populationSize = 12,
        int gamesPerCandidate = 40,
        int maxGenerations = 12,
        int patience = 3,
        int maxTurns = 350)
    {
        var rng = new Random(77777);
        var board = UkEditionLoader.LoadBoard();
        var chanceCards = UkEditionLoader.LoadChanceCards();
        var chestCards = UkEditionLoader.LoadCommunityChestCards();

        var dealmakerWeights = new SmartBotWeights(
            MinCashReserve: 120,
            BuyValueMultiplier: 1.1,
            CompleteMonopolyBonus: 2.2,
            BlockMonopolyBonus: 1.3,
            MaxAuctionBidRatio: 1.0,
            BuildCashBuffer: 150,
            JailExitCashThreshold: 350,
            TradeFairnessRatio: 0.85,
            TradeCashFlexibility: 1.2,
            TradeMonopolyMultiplier: 2.0,
            RiskAppetite: 0.45);

        var modelDir = Path.Combine(Directory.GetCurrentDirectory(), "src", "Monopoly.Core", "Data", "personas");
        Directory.CreateDirectory(modelDir);
        var outPath = Path.Combine(modelDir, "smartbot.anti-dealmaker.json");

        var population = new List<SmartBotWeights> { dealmakerWeights };
        for (var i = 1; i < populationSize; i++)
        {
            population.Add(dealmakerWeights.Mutate(rng, strength: 0.45));
        }

        var bestWinRate = -1.0;
        var bestWeights = dealmakerWeights;
        var stagnant = 0;

        Console.WriteLine("=== Evolving Anti-Dealmaker (1 Challenger vs 3x Dealmakers, baseline = 25.0%) ===");
        for (var gen = 1; gen <= maxGenerations; gen++)
        {
            var results = new (SmartBotWeights Weights, double WinRate)[population.Count];
            Parallel.For(0, population.Count, i =>
            {
                var candidate = population[i];
                var localRng = new Random((gen * 1000) + i);
                var wins = 0;
                for (var g = 0; g < gamesPerCandidate; g++)
                {
                    var engine = new GameEngine(
                        board,
                        new Deck(DeckType.Chance, chanceCards, localRng),
                        new Deck(DeckType.CommunityChest, chestCards, localRng),
                        [
                            new SmartBot("Challenger", "Battleship", candidate),
                            new SmartBot("DM1", "Top Hat", dealmakerWeights),
                            new SmartBot("DM2", "Car", dealmakerWeights),
                            new SmartBot("DM3", "Boot", dealmakerWeights)
                        ],
                        new RandomDiceRoller(localRng),
                        NoOpRenderer.Instance);

                    var winnerId = engine.RunAsync(maxTurns).GetAwaiter().GetResult();
                    if (engine.CreateView().GetPlayer(winnerId).Name == "Challenger")
                        wins++;
                }
                results[i] = (candidate, (double)wins / gamesPerCandidate);
            });

            var ranked = results.OrderByDescending(r => r.WinRate).ToList();
            var genBest = ranked[0];
            Console.WriteLine($"  Gen {gen,2}: best={genBest.WinRate:P1}, avg={ranked.Average(r => r.WinRate):P1} | reserve={genBest.Weights.MinCashReserve:F0}, bid={genBest.Weights.MaxAuctionBidRatio:F2}x, flex={genBest.Weights.TradeCashFlexibility:F2}, fair={genBest.Weights.TradeFairnessRatio:F2}, risk={genBest.Weights.RiskAppetite:F2}");

            if (genBest.WinRate > bestWinRate + 0.005)
            {
                bestWinRate = genBest.WinRate;
                bestWeights = genBest.Weights;
                stagnant = 0;
            }
            else if (++stagnant >= patience)
            {
                Console.WriteLine($"  Converged after {gen} generations.");
                break;
            }

            var elites = ranked.Take(Math.Max(2, populationSize / 3)).Select(r => r.Weights).ToList();
            var nextPop = new List<SmartBotWeights>(elites);
            while (nextPop.Count < populationSize)
            {
                var parent = elites[rng.Next(elites.Count)];
                nextPop.Add(parent.Mutate(rng, Math.Max(0.1, 0.35 - (gen * 0.02))));
            }
            population = nextPop;
        }

        await File.WriteAllTextAsync(outPath, bestWeights.ToJson());
        Console.WriteLine($"\nBest Anti-Dealmaker win rate vs 3x Dealmakers: {bestWinRate:P1} (saved to {outPath})");
        Console.WriteLine(bestWeights.ToJson());
    }
}
