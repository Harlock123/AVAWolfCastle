using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using AVAWolfCastle.Engine;
using AVAWolfCastle.Models;
using AVAWolfCastle.Views;

namespace AVAWolfCastle.Tests;

/// <summary>
/// Draws the game in a real (headless) window at the moments worth showing. Set WOLF_SHOTS to a folder to save them
/// as PNGs: the README's screenshots come from here.
/// </summary>
public sealed class ScreenshotTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wolf-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private (Window W, GameCanvas Canvas, GameEngine G) Open(int seed = 11)
    {
        var g = new GameEngine(seed, HighScoreTable.Load(_dir)) { Silent = true };
        var canvas = new GameCanvas(g, new SoundManager(silent: true), startTimer: false);
        var w = new Window { Width = 1024, Height = 768, Content = canvas };
        w.Show();
        Pump();
        return (w, canvas, g);
    }

    private static void Pump()
    {
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
    }

    private static void Shot(Window w, GameCanvas c, string name, double clock = 0.2)
    {
        c.SetClock(clock);
        c.InvalidateVisual();
        Pump();
        var dir = Environment.GetEnvironmentVariable("WOLF_SHOTS");
        var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        frame.Save(Path.Combine(dir, $"AVAWolfCastle-{name}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    private static void Hold(GameEngine g, PlayerInput input, int steps)
    {
        for (int i = 0; i < steps; i++)
        {
            g.SetInput(input);
            g.Step();
        }
    }

    /// <summary>The room with the most guards (and a door to come in by), and the side to come in by.</summary>
    private static (Room Room, Side By) Busiest(GameEngine g, int min = 2)
    {
        var room = g.Castle.All().Where(r => r != g.Castle.Entrance && r.Guards.Count >= min).OrderByDescending(r => r.Guards.Count).ThenBy(r => r.Chests.Count).First();
        return (room, room.Doors.First());
    }

    /// <summary>Starts a game and waits in the gatehouse while the castle's banner fades.</summary>
    private static void Start(GameEngine g, int rank)
    {
        g.StartGame(rank);
        g.Idle(180);
    }

    /// <summary>A spot no guard can see, a few tiles from the nearest of them.</summary>
    private static Vec Hidden(GameEngine g, Room room)
    {
        Vec best = g.Pos;
        double bestScore = double.MaxValue;
        for (int y = 2; y < Field.Rows - 2; y++)
            for (int x = 2; x < Field.Columns - 2; x++)
            {
                var c = new Cell(x, y);
                if (!room.Walkable(c)) continue;
                g.Pos = c.Center;
                if (room.Guards.Any(gd => g.CanSee(gd))) continue;
                double near = room.Guards.Where(gd => gd.Alive).Min(gd => Vec.Distance(gd.Pos, c.Center));
                double score = Math.Abs(near - 3.5);
                if (score < bestScore) { bestScore = score; best = c.Center; }
            }
        return best;
    }

    private static Guard Sentry(Room room) => room.Guards.First(x => x.Kind == GuardKind.Sentry);

    [AvaloniaFact]
    public void The_title_screen()
    {
        var (w, c, g) = Open();
        g.Idle(30);
        Shot(w, c, "title");
        w.Close();
    }

    [AvaloniaFact]
    public void Sneaking_past_the_watch()
    {
        var (w, c, g) = Open(seed: 21);
        Start(g, 2);
        var (room, by) = Busiest(g, 3);
        g.Teleport(room, Room.Entry(by), by);
        // Tucked out of every guard's sight, while they walk their rounds.
        for (int i = 0; i < 6; i++)
        {
            foreach (var x in room.Guards) { x.State = GuardState.Patrol; x.Spotting = 0; }
            g.Pos = Hidden(g, room);
            // Looking past the nearest guard, not at him (a levelled gun would make him give up).
            var near = room.Guards.OrderBy(x => Vec.Distance(x.Pos, g.Pos)).First().Pos;
            var aim = g.Pos + Vec.FromAngle((near - g.Pos).Angle + 0.6) * 4;
            Hold(g, new PlayerInput { AimAt = aim }, 10);
        }
        Assert.All(room.Guards, x => Assert.NotEqual(GuardState.Alert, x.State));
        Assert.Equal(GameState.Playing, g.State);
        Shot(w, c, "sneak", clock: 0.3);
        w.Close();
    }

    [AvaloniaFact]
    public void A_sentry_gives_up()
    {
        var (w, c, g) = Open(seed: 22);
        Start(g, 0);
        var (room, by) = Busiest(g, 1);
        g.Teleport(room, Room.Entry(by), by);
        var s = Sentry(room);
        foreach (var other in room.Guards.Where(x => x != s)) other.State = GuardState.Dead;
        // Behind him, a few tiles off, gun levelled.
        var behind = s.Pos - Vec.FromAngle(s.Facing) * 3;
        g.Pos = GameEngine.Fits(room, behind, GameEngine.Radius) ? behind : s.Pos + new Vec(0, 3);
        for (int i = 0; i < 120 && s.State != GuardState.Yield; i++)
        {
            if (s.State != GuardState.Yield) { s.State = GuardState.Patrol; s.Spotting = 0; }
            Hold(g, new PlayerInput { AimAt = s.Pos }, 1);
        }
        Assert.Equal(GuardState.Yield, s.State);
        Hold(g, new PlayerInput { AimAt = s.Pos }, 12);
        Shot(w, c, "yield");
        w.Close();
    }

    [AvaloniaFact]
    public void Picking_a_lock()
    {
        var (w, c, g) = Open(seed: 23);
        Start(g, 1);
        var room = g.Castle.All().First(r => r != g.Castle.Entrance && r.Chests.Count >= 2);
        g.Teleport(room, Room.Entry(room.Doors.First()), room.Doors.First());
        foreach (var x in room.Guards) x.State = GuardState.Dead;
        foreach (var x in room.Guards) x.Searched = true;
        var chest = room.Chests[0];
        var stand = chest.Cell.Neighbours().First(room.Walkable);
        g.Pos = stand.Center;
        Hold(g, new PlayerInput { AimAt = chest.Center, Search = true }, 1);
        Hold(g, new PlayerInput { AimAt = chest.Center }, 70);
        Assert.NotNull(g.Searching);
        Shot(w, c, "search");
        w.Close();
    }

    [AvaloniaFact]
    public void A_firefight()
    {
        var (w, c, g) = Open(seed: 24);
        Start(g, 3);
        var (room, by) = Busiest(g, 3);
        g.Teleport(room, Room.Entry(by), by);
        var target = room.Guards.OrderBy(x => Vec.Distance(x.Pos, g.Pos)).First();
        // A shot rouses the room, and they come.
        for (int i = 0; i < 60 * 3 && g.State == GameState.Playing; i++)
        {
            Hold(g, new PlayerInput { AimAt = target.Pos, Fire = i % 40 == 0 }, 1);
            if (i > 100 && g.Shots.Count(s => !s.FromPlayer) >= 1 && g.Shots.Any(s => s.FromPlayer)) break;
        }
        Assert.Contains(room.Guards, x => x.State == GuardState.Alert);
        Shot(w, c, "firefight", clock: 0.35);
        w.Close();
    }

    [AvaloniaFact]
    public void A_grenade_through_a_cracked_wall()
    {
        var (w, c, g) = Open(seed: 25);
        Start(g, 1);
        var room = g.Castle.All().FirstOrDefault(r => r != g.Castle.Entrance && Cracked(r).Any()) ?? g.Castle.Entrance;
        g.Teleport(room, Room.Entry(room.Doors.First()), room.Doors.First());
        foreach (var x in room.Guards) x.State = GuardState.Dead;
        var crack = Cracked(room).FirstOrDefault(new Cell(15, 10));
        var stand = room.PathTo(Cell.At(g.Pos), x => Vec.Distance(x.Center, crack.Center) is > 3.5 and < 5).LastOrDefault(Cell.At(g.Pos));
        g.Pos = stand.Center;
        g.Give(ItemKind.Grenades, 1);
        Hold(g, new PlayerInput { AimAt = crack.Center, Grenade = true }, 1);
        Hold(g, new PlayerInput { AimAt = crack.Center }, (int)(Grenade.Fuse * 60) + 6);
        Shot(w, c, "grenade");
        w.Close();
    }

    private static IEnumerable<Cell> Cracked(Room r)
    {
        for (int y = 1; y < Field.Rows - 1; y++)
            for (int x = 1; x < Field.Columns - 1; x++)
                if (r.Tiles[x, y] == Tile.Cracked) yield return new Cell(x, y);
    }

    [AvaloniaFact]
    public void In_uniform()
    {
        var (w, c, g) = Open(seed: 26);
        Start(g, 2);
        var (room, by) = Busiest(g, 2);
        g.Teleport(room, Room.Entry(by), by);
        g.Give(ItemKind.Uniform);
        Hold(g, new PlayerInput { Uniform = true }, 1);
        foreach (var x in room.Guards) { x.State = GuardState.Patrol; }
        var s = Sentry(room);
        var near = s.Pos + Vec.FromAngle(s.Facing) * 3.2;
        if (GameEngine.Fits(room, near, GameEngine.Radius)) g.Pos = near;
        Hold(g, new PlayerInput { AimAt = g.Pos + new Vec(3, 0) }, 40);
        Shot(w, c, "uniform");
        w.Close();
    }

    [AvaloniaFact]
    public void The_war_plans()
    {
        var (w, c, g) = Open(seed: 27);
        Start(g, 0);
        var room = g.Castle.PlansRoom;
        g.Teleport(room, Room.Entry(room.Doors.First()), room.Doors.First());
        foreach (var x in room.Guards) { x.State = GuardState.Dead; x.Searched = true; }
        var chest = room.Chests.First(ch => ch.Contents == ItemKind.Plans);
        g.Pos = chest.Cell.Neighbours().First(room.Walkable).Center;
        Hold(g, new PlayerInput { AimAt = chest.Center, Search = true }, 1);
        Hold(g, new PlayerInput { AimAt = chest.Center }, (int)(GameEngine.SearchChestSeconds * 60) + 20);
        Assert.True(g.HasPlans);
        Shot(w, c, "plans");
        w.Close();
    }

    [AvaloniaFact]
    public void Out_of_the_gate()
    {
        var (w, c, g) = Open(seed: 28);
        Start(g, 0);
        g.Give(ItemKind.Plans);
        g.Pos = Room.Entry(Side.South);
        Hold(g, new PlayerInput { MoveY = 1 }, 40);
        Assert.Equal(GameState.Escaped, g.State);
        g.Idle(30);
        Shot(w, c, "escape");
        w.Close();
    }

    [AvaloniaFact]
    public void Captured_initials_and_the_high_scores()
    {
        var (w, c, g) = Open(seed: 4);
        Start(g, 1);
        var (room, by) = Busiest(g, 2);
        g.Teleport(room, Room.Entry(by), by);
        // Two Iron Guards, and the agent standing in the open with an empty gun.
        room.Guards.Clear();
        foreach (var at in new[] { new Vec(12, 7), new Vec(18, 7) })
            room.Guards.Add(new Guard { Kind = GuardKind.Elite, Pos = at, Home = at, Health = 2, Route = [at], Facing = Math.PI / 2, HomeFacing = Math.PI / 2 });
        for (int i = 0; i < 60 * 300 && g.State == GameState.Playing; i++)
        {
            foreach (var x in room.Guards) x.State = GuardState.Alert;
            if (g.Grace > 0) g.Pos = new Vec(15, 11);
            Hold(g, new PlayerInput { AimAt = new Vec(15, 18) }, 1);
        }
        Assert.Equal(GameState.GameOver, g.State);
        g.Idle(60);
        Shot(w, c, "captured");
        if (!g.HighScores.Qualifies(g.Score)) g.AddScore(g.HighScores.Entries[^1].Score + 1 - g.Score);
        g.Idle(60 * 5);
        Assert.Equal(GameState.EnterInitials, g.State);
        g.Initials!.Type('A');
        g.Initials.Type('V');
        Shot(w, c, "initials");
        g.Initials.Type('A');
        g.Idle(5);
        Assert.Equal(GameState.HighScores, g.State);
        Assert.Equal("AVA", g.HighScores.Entries[g.NewEntryIndex].Initials);
        g.Idle(20);
        Shot(w, c, "high-scores");
        w.Close();
    }

    [AvaloniaFact]
    public void A_click_aims_and_fires()
    {
        var (w, c, g) = Open();
        Start(g, 0);
        g.Idle(60);
        var aim = g.Pos + new Vec(0, -5);
        int bullets = g.Bullets;
        c.Click(GameCanvas.ToScreen(aim));
        g.Step();
        Assert.Equal(bullets - 1, g.Bullets);
        Assert.True(Math.Abs(Angles.Diff(g.Facing, (aim - g.Pos).Angle)) < 0.01);
        var shot = Assert.Single(g.Shots);
        Assert.True(shot.Velocity.Y < 0);
        w.Close();
    }
}
