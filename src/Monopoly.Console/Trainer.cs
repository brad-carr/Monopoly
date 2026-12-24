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

        for (var round = 1; round <= rsiRounds; round++)
        {
            Console.WriteLine($"--- RSI Round {round} (challenger vs 2x Champion) ---");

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
                        var engine = new GameEngine(
                            board,
                            new Deck(DeckType.Chance, chanceCards, localRng),
                            new Deck(DeckType.CommunityChest, chestCards, localRng),
                            [
                                new SmartBot("Challenger", "Battleship", candidate),
                                new SmartBot("ChampA", "Top Hat", champion),
                                new SmartBot("ChampB", "Car", champion)
                            ],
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
}
