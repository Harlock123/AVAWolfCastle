using AVAWolfCastle.Engine;
using AVAWolfCastle.Models;

namespace AVAWolfCastle.Tests;

public sealed class GameplayTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wolf-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private GameEngine NewGame(int seed = 7, int rank = 0)
    {
        var g = new GameEngine(seed, HighScoreTable.Load(_dir)) { Silent = true };
        g.StartGame(rank);
        g.Idle(60);     // past the grace of coming in
        return g;
    }

    /// <summary>The player alone in the gatehouse, emptied of furniture and chests, standing in the middle.</summary>
    private static Room Bare(GameEngine g)
    {
        var room = g.Room;
        for (int y = 1; y < Field.Rows - 1; y++)
            for (int x = 1; x < Field.Columns - 1; x++)
                room.Tiles[x, y] = Tile.Floor;
        room.Chests.Clear();
        room.Guards.Clear();
        g.Pos = new Vec(15, 10);
        return room;
    }

    private static Guard Post(Room room, GuardKind kind, Vec at, double facing)
    {
        var g = new Guard { Kind = kind, Pos = at, Home = at, Facing = facing, HomeFacing = facing, Health = GuardSpec.All[kind].Health, Route = [at] };
        room.Guards.Add(g);
        return g;
    }

    private static void Hold(GameEngine g, PlayerInput input, int steps)
    {
        for (int i = 0; i < steps; i++)
        {
            g.SetInput(input);
            g.Step();
        }
    }

    private static PlayerInput AimAt(Vec at) => new() { AimAt = at };

    // ----- the castles ---------------------------------------------------------------------------

    [Fact]
    public void Every_castle_joins_up_with_the_plans_a_uniform_and_a_vest_inside()
    {
        for (int rank = 0; rank < Rank.All.Count; rank++)
            foreach (int seed in new[] { 1, 2, 3 })
            {
                var c = new Castle(seed * 100 + rank, rank);
                Assert.Equal(Rank.All[rank].Width * Rank.All[rank].Height, c.All().Count());
                Assert.True(c.Entrance.Gate);
                Assert.Equal(c.Height - 1, c.Entrance.Y);
                Assert.All(c.All(), r => Assert.True(r == c.Entrance || c.Route(c.Entrance, r).Count > 0, $"room {r.X},{r.Y} can't be reached"));
                var chests = c.All().SelectMany(r => r.Chests).ToList();
                Assert.Single(chests, ch => ch.Contents == ItemKind.Plans);
                Assert.Contains(c.PlansRoom.Chests, ch => ch.Contents == ItemKind.Plans);
                Assert.Single(chests, ch => ch.Contents == ItemKind.Uniform);
                Assert.Single(chests, ch => ch.Contents == ItemKind.Vest);
                Assert.Empty(c.Entrance.Guards);
                Assert.Equal(c.All().Max(r => c.Route(c.Entrance, r).Count), c.Route(c.Entrance, c.PlansRoom).Count);
            }
    }

    [Fact]
    public void Every_room_is_open_from_door_to_door_with_its_chests_and_guards_in_reach()
    {
        foreach (int seed in new[] { 4, 5, 6 })
        {
            var c = new Castle(seed, 6);
            foreach (var r in c.All())
            {
                var doors = r.Doors.Concat(r.Gate ? [Side.South] : []).ToList();
                foreach (var s in doors) Assert.All(Room.DoorCells(s), d => Assert.True(r.Walkable(d)));
                var from = Room.DoorCells(doors[0]).First();
                foreach (var s in doors) Assert.True(r.Reachable(from, Room.DoorCells(s).First()), $"{r.Name}: door {s} cut off");
                foreach (var ch in r.Chests) Assert.Contains(ch.Cell.Neighbours(), n => r.Walkable(n) && r.Reachable(from, n));
                foreach (var gd in r.Guards)
                {
                    Assert.True(r.Reachable(from, Cell.At(gd.Pos)));
                    Assert.All(Enum.GetValues<Side>(), s => Assert.True(Vec.Distance(Room.Entry(s), gd.Pos) >= 7 || r.Gate));
                }
            }
        }
    }

    [Fact]
    public void Castles_grow_and_their_guard_hardens_with_rank()
    {
        Assert.Equal(8, Rank.All.Count);
        for (int i = 1; i < Rank.All.Count; i++)
        {
            Assert.True(Rank.All[i].Width * Rank.All[i].Height >= Rank.All[i - 1].Width * Rank.All[i - 1].Height);
            Assert.True(Rank.All[i].EliteChance >= Rank.All[i - 1].EliteChance);
        }
        Assert.DoesNotContain(new Castle(9, 0).All().SelectMany(r => r.Guards), x => x.Kind == GuardKind.Elite);
        Assert.Contains(new Castle(9, 7).All().SelectMany(r => r.Guards), x => x.Kind == GuardKind.Elite);
    }

    // ----- moving about --------------------------------------------------------------------------

    [Fact]
    public void Walls_stop_the_player_and_doors_lead_to_the_next_room()
    {
        var g = NewGame();
        var room = Bare(g);
        g.Pos = new Vec(5, 1.5);
        var side = room.Doors.First(s => s != Side.South);
        // Into a wall, away from any door: the player stops at it.
        Hold(g, new PlayerInput { MoveX = 0, MoveY = -1 }, 60);
        Assert.Same(room, g.Room);
        Assert.Equal(1 + GameEngine.Radius, g.Pos.Y, 0.05);
        // Out through a real door.
        var next = g.Castle.Neighbour(room, side)!;
        g.Pos = Room.Entry(side);
        var dir = (Room.Beyond(side) - g.Pos).Normalized;
        for (int i = 0; i < 120 && g.Room == room; i++) Hold(g, new PlayerInput { MoveX = dir.X, MoveY = dir.Y }, 1);
        Assert.Same(next, g.Room);
        Assert.True(next.Visited);
        Assert.True(Vec.Distance(g.Pos, Room.Entry(Room.Opposite(side))) < 0.5);
    }

    [Fact]
    public void Out_of_the_gate_with_the_plans_is_a_promotion()
    {
        var g = NewGame();
        g.Give(ItemKind.Plans);
        int score = g.Score;
        g.Pos = Room.Entry(Side.South);
        Hold(g, new PlayerInput { MoveY = 1 }, 60);
        Assert.Equal(GameState.Escaped, g.State);
        Assert.Equal(1, g.RankIndex);
        Assert.Equal(score + GameEngine.EscapePoints, g.Score);
        g.Idle((int)(GameEngine.EscapedSeconds * 60) + 2);
        Assert.Equal(GameState.Playing, g.State);
        Assert.Equal(Rank.All[1], g.Castle.Rank);
        Assert.False(g.HasPlans);
        Assert.Equal(Rank.All[1].Bullets, g.Bullets);
    }

    [Fact]
    public void Out_of_the_gate_without_the_plans_is_no_promotion()
    {
        var g = NewGame();
        g.Pos = Room.Entry(Side.South);
        Hold(g, new PlayerInput { MoveY = 1 }, 60);
        Assert.Equal(GameState.Escaped, g.State);
        Assert.Equal(0, g.RankIndex);
        g.Idle((int)(GameEngine.EscapedSeconds * 60) + 2);
        Assert.Equal(1, g.Castles);
        Assert.Equal(Rank.All[0], g.Castle.Rank);
    }

    // ----- searching -----------------------------------------------------------------------------

    [Fact]
    public void Picking_a_chests_lock_takes_time_and_moving_gives_it_up()
    {
        var g = NewGame();
        var room = Bare(g);
        var chest = new Chest { Cell = new Cell(15, 8), Contents = ItemKind.Bullets, Amount = 5 };
        room.Chests.Add(chest);
        g.Pos = new Vec(15.5, 9.5);
        int bullets = g.Bullets;
        Hold(g, new PlayerInput { Search = true }, 1);
        Assert.Same(chest, g.Searching);
        Hold(g, new PlayerInput { MoveX = 1 }, 1);
        Assert.Null(g.Searching);
        g.Pos = new Vec(15.5, 9.5);
        Hold(g, new PlayerInput { Search = true }, 1);
        Hold(g, new PlayerInput(), (int)(GameEngine.SearchChestSeconds * 60) - 10);
        Assert.False(chest.Opened);
        Hold(g, new PlayerInput(), 15);
        Assert.True(chest.Opened);
        Assert.Equal(bullets + 5, g.Bullets);
    }

    [Fact]
    public void A_bullet_bursts_a_lock_but_a_chest_of_grenades_goes_up()
    {
        var g = NewGame();
        var room = Bare(g);
        var plain = new Chest { Cell = new Cell(20, 10), Contents = ItemKind.Treasure, Treasure = "A GOLD GOBLET" };
        var bomb = new Chest { Cell = new Cell(10, 10), Contents = ItemKind.Grenades, Amount = 2 };
        room.Chests.Add(plain);
        room.Chests.Add(bomb);
        Hold(g, new PlayerInput { AimAt = plain.Center, Fire = true }, 30);
        Assert.True(plain.Broken);
        Assert.False(plain.Opened);
        g.Pos = new Vec(19.5, 10.5);
        Hold(g, new PlayerInput { Search = true }, 1);
        Hold(g, new PlayerInput(), (int)(GameEngine.SearchBrokenSeconds * 60) + 2);
        Assert.True(plain.Opened);
        Assert.Equal(Castle.TreasureValue("A GOLD GOBLET"), g.Score);
        Hold(g, new PlayerInput { AimAt = bomb.Center, Fire = true }, 40);
        Assert.True(bomb.Opened);
        Assert.Equal(ItemKind.Empty, bomb.Contents);
        Assert.Contains(g.Effects, e => e.Kind == EffectKind.Blast);
    }

    [Fact]
    public void The_plans_uniform_and_vest_are_carried()
    {
        var g = NewGame();
        g.Give(ItemKind.Vest);
        g.Give(ItemKind.Uniform);
        g.Give(ItemKind.Plans);
        Assert.Equal(GameEngine.MaxArmor, g.Armor);
        Assert.True(g.HasUniform);
        Assert.True(g.HasPlans);
        Hold(g, new PlayerInput { Uniform = true }, 1);
        Assert.True(g.Disguised);
        Hold(g, new PlayerInput { Uniform = true }, 1);
        Assert.False(g.Disguised);
    }

    // ----- the guards ----------------------------------------------------------------------------

    [Fact]
    public void A_guard_sees_ahead_but_not_behind_him_or_through_a_wall()
    {
        var g = NewGame();
        var room = Bare(g);
        var guard = Post(room, GuardKind.Sentry, new Vec(10, 10), 0);   // facing east, toward the player at x 15
        Assert.True(g.CanSee(guard));
        guard.Facing = Math.PI;
        Assert.False(g.CanSee(guard));
        guard.Facing = 0;
        for (int y = 5; y < 15; y++) room.Tiles[12, y] = Tile.Wall;
        Assert.False(g.CanSee(guard));
        for (int y = 5; y < 15; y++) room.Tiles[12, y] = Tile.Table;     // tables don't block sight
        Assert.True(g.CanSee(guard));
        g.Pos = new Vec(25, 10);                                          // too far
        Assert.False(g.CanSee(guard));
    }

    [Fact]
    public void A_sentry_who_spots_the_player_raises_the_room()
    {
        var g = NewGame();
        var room = Bare(g);
        var a = Post(room, GuardKind.Sentry, new Vec(10, 10), 0);
        var b = Post(room, GuardKind.Sentry, new Vec(25, 4), Math.PI);   // facing away, out of sight
        Hold(g, new PlayerInput(), 10);
        Assert.Equal(GuardState.Patrol, a.State);
        Hold(g, new PlayerInput(), 40);
        Assert.Equal(GuardState.Alert, a.State);
        Assert.Equal(GuardState.Alert, b.State);
        Assert.Equal(1, g.Alarms);
    }

    [Fact]
    public void A_levelled_gun_makes_an_unwary_sentry_give_up_but_never_an_iron_guard()
    {
        var g = NewGame();
        var room = Bare(g);
        var sentry = Post(room, GuardKind.Sentry, new Vec(18, 10), 0);   // facing away
        var elite = Post(room, GuardKind.Elite, new Vec(15, 13), Math.PI / 2);
        Hold(g, AimAt(sentry.Pos), (int)(GameEngine.YieldSeconds * 60) + 3);
        Assert.Equal(GuardState.Yield, sentry.State);
        Assert.Equal(1, g.GuardsYielded);
        Assert.Equal(GameEngine.YieldPoints, g.Score);
        Hold(g, AimAt(elite.Pos), 60);
        Assert.NotEqual(GuardState.Yield, elite.State);
    }

    [Fact]
    public void An_empty_gun_cows_nobody()
    {
        var g = NewGame();
        var room = Bare(g);
        var sentry = Post(room, GuardKind.Sentry, new Vec(18, 10), 0);
        while (g.Bullets > 0) Hold(g, new PlayerInput { AimAt = new Vec(15, 2), Fire = true }, 25);
        Calm(sentry);
        Hold(g, AimAt(sentry.Pos), 60);
        Assert.NotEqual(GuardState.Yield, sentry.State);
    }

    private static void Calm(Guard x)
    {
        x.State = GuardState.Patrol;
        x.Facing = 0;
        x.Spotting = 0;
    }

    [Fact]
    public void A_surrendered_guard_acts_again_once_the_gun_is_off_him()
    {
        var g = NewGame();
        var room = Bare(g);
        var sentry = Post(room, GuardKind.Sentry, new Vec(18, 10), 0);
        Hold(g, AimAt(sentry.Pos), 30);
        Assert.Equal(GuardState.Yield, sentry.State);
        Hold(g, AimAt(new Vec(15, 2)), (int)(GameEngine.RecoverSeconds * 60) - 20);
        Assert.Equal(GuardState.Yield, sentry.State);
        Hold(g, AimAt(new Vec(15, 2)), 30);
        Assert.Equal(GuardState.Alert, sentry.State);
        // Cowed again, he scores nothing the second time.
        var score = g.Score;
        sentry.State = GuardState.Patrol;
        sentry.Facing = 0;
        Hold(g, AimAt(sentry.Pos), 40);
        Assert.Equal(GuardState.Yield, sentry.State);
        Assert.Equal(score, g.Score);
        Assert.Equal(1, g.GuardsYielded);
    }

    [Fact]
    public void Searching_a_surrendered_guard_disarms_him_and_he_runs_for_help()
    {
        var g = NewGame();
        var room = Bare(g);
        var sentry = Post(room, GuardKind.Sentry, new Vec(16.2, 10), 0);
        var other = Post(room, GuardKind.Sentry, new Vec(26, 3), Math.PI / 2);
        Hold(g, AimAt(sentry.Pos), 30);
        Assert.Equal(GuardState.Yield, sentry.State);
        Hold(g, new PlayerInput { AimAt = sentry.Pos, Search = true }, (int)(GameEngine.SearchGuardSeconds * 60) + 3);
        Assert.True(sentry.Searched);
        Assert.True(sentry.Disarmed);
        g.Pos = new Vec(5, 10);
        Hold(g, AimAt(new Vec(2, 10)), (int)(GameEngine.RecoverSeconds * 60) + 10);
        Assert.Equal(GuardState.Fled, sentry.State);
        Assert.Equal(GuardState.Alert, other.State);
    }

    [Fact]
    public void In_uniform_the_sentries_take_you_for_one_of_theirs_but_not_up_close_and_never_the_iron_guard()
    {
        var g = NewGame();
        var room = Bare(g);
        g.Give(ItemKind.Uniform);
        Hold(g, new PlayerInput { Uniform = true }, 1);
        var sentry = Post(room, GuardKind.Sentry, new Vec(10, 10), 0);
        Hold(g, new PlayerInput(), 120);
        Assert.Equal(GuardState.Patrol, sentry.State);
        // Right in front of him (wherever his gaze has swept to), he looks twice.
        g.Pos = sentry.Pos + Vec.FromAngle(sentry.Facing) * 1.8;
        Hold(g, new PlayerInput { AimAt = g.Pos + Vec.FromAngle(sentry.Facing) * 5 }, 120);
        Assert.Equal(GuardState.Alert, sentry.State);

        var g2 = NewGame(seed: 8);
        var room2 = Bare(g2);
        g2.Give(ItemKind.Uniform);
        Hold(g2, new PlayerInput { Uniform = true }, 1);
        var elite = Post(room2, GuardKind.Elite, new Vec(10, 10), 0);
        Hold(g2, new PlayerInput(), 60);
        Assert.Equal(GuardState.Alert, elite.State);
    }

    [Fact]
    public void A_shot_rouses_the_whole_room_and_running_footsteps_turn_heads()
    {
        var g = NewGame();
        var room = Bare(g);
        var near = Post(room, GuardKind.Sentry, new Vec(18, 10), 0);      // facing away
        var far = Post(room, GuardKind.Sentry, new Vec(27, 17), 0);
        Hold(g, new PlayerInput { MoveY = 0.0001 }, 30);                    // creeping: nobody hears
        Assert.Equal(GuardState.Patrol, near.State);
        g.Pos = new Vec(14, 8);
        Hold(g, new PlayerInput { MoveX = 1, Run = true }, 30);
        Assert.Equal(GuardState.Look, near.State);
        Assert.Equal(GuardState.Patrol, far.State);
        Hold(g, new PlayerInput { AimAt = new Vec(14, 1), Fire = true }, 2);
        Assert.Equal(GuardState.Alert, far.State);
    }

    [Fact]
    public void A_sentry_falls_to_one_bullet_and_an_iron_guard_to_two()
    {
        var g = NewGame();
        var room = Bare(g);
        var sentry = Post(room, GuardKind.Sentry, new Vec(20, 10), Math.PI);
        Hold(g, new PlayerInput { AimAt = sentry.Pos, Fire = true }, 25);
        Assert.Equal(GuardState.Dead, sentry.State);
        Assert.Equal(GuardSpec.All[GuardKind.Sentry].Points, g.Score);
        Hold(g, new PlayerInput(), 30);       // the gun cools
        var elite = Post(room, GuardKind.Elite, new Vec(15, 13), -Math.PI / 2);
        Hold(g, new PlayerInput { AimAt = elite.Pos, Fire = true }, 12);
        Assert.True(elite.Alive);
        Assert.Equal(1, elite.Health);
        for (int i = 0; i < 120 && elite.Alive; i++) Hold(g, new PlayerInput { AimAt = elite.Pos, Fire = true }, 1);
        Assert.Equal(GuardState.Dead, elite.State);
        Assert.True(elite.Searchable);
    }

    [Fact]
    public void Guards_shoot_the_vest_takes_the_first_hits_and_a_fall_costs_a_life()
    {
        var g = NewGame();
        var room = Bare(g);
        g.Give(ItemKind.Vest);
        var gunner = Post(room, GuardKind.Elite, new Vec(15, 13), -Math.PI / 2);
        gunner.State = GuardState.Alert;
        for (int i = 0; i < 60 * 20 && g.Armor > 0; i++) Hold(g, AimAt(new Vec(2, 2)), 1);
        Assert.Equal(GameEngine.MaxHealth, g.Health);
        for (int i = 0; i < 60 * 30 && g.Lives == GameEngine.StartingLives; i++) Hold(g, AimAt(new Vec(2, 2)), 1);
        Assert.Equal(GameEngine.StartingLives - 1, g.Lives);
        Assert.Equal(GameEngine.MaxHealth, g.Health);
        Assert.Equal(GuardState.Patrol, gunner.State);
        Assert.True(g.Grace > 0);
    }

    [Fact]
    public void Losing_the_last_life_is_capture()
    {
        var g = NewGame();
        var room = Bare(g);
        var gunner = Post(room, GuardKind.Elite, new Vec(15, 13), -Math.PI / 2);
        for (int i = 0; i < 60 * 120 && g.State == GameState.Playing; i++)
        {
            gunner.State = GuardState.Alert;
            g.Pos = new Vec(15, 10);
            Hold(g, AimAt(new Vec(2, 2)), 1);
        }
        Assert.Equal(GameState.GameOver, g.State);
        Assert.Equal(0, g.Lives);
    }

    [Fact]
    public void A_grenade_blows_cracked_walls_and_crates_apart_and_fells_guards_nearby()
    {
        var g = NewGame();
        var room = Bare(g);
        room.Tiles[20, 10] = Tile.Cracked;
        room.Tiles[20, 11] = Tile.Crate;
        var guard = Post(room, GuardKind.Elite, new Vec(19, 9), 0);      // facing away
        Hold(g, new PlayerInput { AimAt = new Vec(19.3, 10.5), Grenade = true }, 1);
        Assert.Single(g.Thrown);
        Hold(g, new PlayerInput(), (int)(Grenade.Fuse * 60) + 2);
        Assert.Equal(Tile.Rubble, room.Tiles[20, 10]);
        Assert.Equal(Tile.Rubble, room.Tiles[20, 11]);
        Assert.Equal(GuardState.Dead, guard.State);
        Assert.Equal(GameEngine.MaxHealth, g.Health);
    }

    [Fact]
    public void A_grenade_at_your_own_feet_hurts()
    {
        var g = NewGame();
        Bare(g);
        Hold(g, new PlayerInput { AimAt = g.Pos + new Vec(0.5, 0), Grenade = true }, 1);
        Hold(g, new PlayerInput(), (int)(Grenade.Fuse * 60) + 2);
        Assert.Equal(GameEngine.MaxHealth - 2, g.Health);
    }

    [Fact]
    public void Every_third_alarm_sends_an_iron_guard_hunting_room_to_room()
    {
        var g = NewGame(seed: 3, rank: 4);
        var room = Bare(g);
        for (int i = 0; i < GameEngine.AlarmsPerHunter; i++)
        {
            foreach (var x in room.Guards) x.State = GuardState.Patrol;
            if (room.Guards.Count == 0) Post(room, GuardKind.Sentry, new Vec(25, 17), 0);
            Hold(g, new PlayerInput { AimAt = new Vec(15, 1), Fire = true }, 25);
        }
        Assert.Equal(GameEngine.AlarmsPerHunter, g.Alarms);
        var hunter = g.Castle.All().SelectMany(r => r.Guards).Single(x => x.Hunter);
        Assert.NotSame(room, g.Castle.All().First(r => r.Guards.Contains(hunter)));
        for (int i = 0; i < 60 * 40 && !room.Guards.Contains(hunter); i++) Hold(g, new PlayerInput(), 1);
        Assert.Contains(hunter, room.Guards);
        Assert.Equal(GuardState.Alert, hunter.State);
    }

    // ----- whole games ---------------------------------------------------------------------------

    [Fact]
    public void The_computer_player_steals_the_plans_from_the_first_castle()
    {
        foreach (int seed in new[] { 1, 2, 3, 4 })
        {
            var g = new GameEngine(seed, HighScoreTable.Load(_dir)) { Silent = true };
            g.StartGame();
            var pilot = new AttractPilot();
            for (int i = 0; i < 60 * 60 * 10 && g.State == GameState.Playing; i++)
            {
                pilot.Act(g, Field.Step);
                g.Step();
            }
            Assert.Equal(GameState.Escaped, g.State);
            Assert.Equal(1, g.RankIndex);
        }
    }

    [Fact]
    public void The_same_seed_plays_the_same_game()
    {
        int Play()
        {
            var g = new GameEngine(42, HighScoreTable.Load(_dir)) { Silent = true };
            g.StartGame();
            var pilot = new AttractPilot();
            for (int i = 0; i < 60 * 120; i++)
            {
                if (g.State == GameState.Playing) pilot.Act(g, Field.Step);
                g.Step();
            }
            return g.Score * 31 + (int)(g.Pos.X * 100) + g.Castle.All().Count(r => r.Visited);
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void The_demonstration_starts_by_itself_and_ends_with_the_tables()
    {
        var g = new GameEngine(5, HighScoreTable.Load(_dir)) { Silent = true };
        g.Idle((int)(GameEngine.TitleIdleSeconds * 60) + 2);
        Assert.Equal(GameState.Attract, g.State);
        var start = g.Pos;
        g.Idle(120);
        Assert.NotEqual(start, g.Pos);
        for (int i = 0; i < 60 * (GameEngine.AttractSeconds + 10) && g.State is GameState.Attract or GameState.Escaped; i++) g.Step();
        Assert.Equal(GameState.HighScores, g.State);
        g.Idle((int)(GameEngine.HighScoreSeconds * 60) + 2);
        Assert.Equal(GameState.Title, g.State);
    }

    [Fact]
    public void Pause_stops_the_game()
    {
        var g = NewGame();
        var pos = g.Pos;
        g.Pause();
        Hold(g, new PlayerInput { MoveX = 1 }, 60);
        Assert.Equal(pos, g.Pos);
        g.Resume();
        Hold(g, new PlayerInput { MoveX = 0, MoveY = -1 }, 30);
        Assert.NotEqual(pos, g.Pos);
    }

    // ----- high scores, initials, sounds ----------------------------------------------------------

    [Fact]
    public void A_high_score_is_entered_and_kept()
    {
        var table = HighScoreTable.Load(_dir);
        Assert.Equal(HighScoreTable.Size, table.Entries.Count);
        Assert.False(table.Qualifies(table.Entries[^1].Score));
        Assert.Equal(0, table.Insert("ZED", table.TopScore + 1, 5));
        table.Save();
        var again = HighScoreTable.Load(_dir);
        Assert.Equal("ZED", again.Entries[0].Initials);
        Assert.Equal(5, again.Entries[0].Rank);
    }

    [Fact]
    public void Initials_can_be_typed_or_dialled()
    {
        var e = new InitialsEntry("AAA");
        e.Type('w');
        e.Cycle(1);
        e.Advance();
        e.Type('F');
        Assert.True(e.IsDone);
        Assert.Equal("WBF", e.Initials);
    }

    [Fact]
    public void Every_sound_has_a_file()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Sounds");
        foreach (var s in Enum.GetValues<Sfx>())
            Assert.True(File.Exists(Path.Combine(folder, $"{s}.wav")), $"missing Sounds/{s}.wav");
    }
}
