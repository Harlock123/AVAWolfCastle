using AVAWolfCastle.Engine;
using AVAWolfCastle.Models;

namespace AVAWolfCastle.Tests;

/// <summary>
/// Not a test: prints how the computer player fares, castle by castle, for tuning. Run with WOLF_BALANCE=1.
/// </summary>
public sealed class BalanceProbe(ITestOutputHelper output)
{
    [Fact]
    public void Report()
    {
        if (Environment.GetEnvironmentVariable("WOLF_BALANCE") != "1") return;
        var dir = Path.Combine(Path.GetTempPath(), "wolf-balance-" + Guid.NewGuid().ToString("N"));
        foreach (int seed in new[] { 1, 2, 3, 4 })
        {
            var g = new GameEngine(seed, HighScoreTable.Load(dir)) { Silent = true };
            g.StartGame();
            var pilot = new AttractPilot();
            var log = new List<string>();
            double castleStart = 0;
            int lives = g.Lives;
            for (int i = 0; i < 60 * 60 * 40 && g.State is GameState.Playing or GameState.Escaped; i++)
            {
                var before = g.State;
                if (g.State == GameState.Playing) pilot.Act(g, Field.Step);
                g.Step();
                if (before == GameState.Playing && g.State == GameState.Escaped)
                {
                    log.Add($"{g.Banner,-20} {g.Banner2,-34} t {g.PlayTime - castleStart,6:0}s lives {g.Lives} alarms {g.Alarms,2} bullets {g.Bullets,2} downs {g.GuardsDown,3} yields {g.GuardsYielded,3}");
                    castleStart = g.PlayTime;
                }
                if (g.Lives < lives) { log.Add($"   lost a life in {g.Room.Name} ({g.Rank.Name}) at {g.PlayTime:0}s"); lives = g.Lives; }
            }
            output.WriteLine($"== seed {seed}: {g.State} rank {g.Rank.Name} castles {g.Castles} score {g.Score} time {g.PlayTime:0}s room {g.Room.Name} visited {g.Castle.All().Count(r => r.Visited)}/{g.Castle.Width * g.Castle.Height}");
            foreach (var l in log) output.WriteLine("   " + l);
        }
    }
}
