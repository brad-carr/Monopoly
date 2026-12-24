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
}
