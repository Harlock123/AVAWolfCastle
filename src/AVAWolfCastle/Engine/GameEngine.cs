using AVAWolfCastle.Models;

namespace AVAWolfCastle.Engine;

/// <summary>The game's screens, from the title through a game to the high-score table.</summary>
public enum GameState { Title, Attract, Playing, Paused, Escaped, GameOver, EnterInitials, HighScores }

/// <summary>Sounds the engine asks for; the host decides how they sound.</summary>
public enum Sfx
{
    Shot, GuardShot, Empty, Ricochet, Hit, Hurt, GuardDown, Yield, Alarm, Huh, Step, Throw, Boom, Unlock, Searching,
    Pickup, Treasure, Plans, Uniform, Door, Die, Escape, GameOver, Victory,
}

/// <summary>
/// The whole game, with no UI: give it the player's input with <see cref="SetInput"/>, call <see cref="Update"/> with
/// the elapsed time, and draw what it exposes. It runs in fixed 60 Hz steps, so a given seed always plays the same way.
/// </summary>
public sealed partial class GameEngine
{
    public const int StartingLives = 3;
    public const int MaxHealth = 3;
    public const int MaxArmor = 2;
    public const double Radius = 0.33;
    public const double SneakSpeed = 3.0;
    public const double RunSpeed = 5.2;
    public const double FireCooldown = 0.35;
    public const double GrenadeCooldown = 0.8;
    public const double GrenadeRange = 7;
    public const double SearchChestSeconds = 2.0;
    public const double SearchBrokenSeconds = 0.3;
    public const double SearchGuardSeconds = 1.0;
    public const double SearchReach = 1.35;
    public const int YieldPoints = 100;
    public const int PlansPoints = 1000;
    public const int EscapePoints = 2000;
    public const int AlarmsPerHunter = 3;
    public const double TitleIdleSeconds = 15;
    public const double AttractSeconds = 80;
    public const double HighScoreSeconds = 9;
    public const double EscapedSeconds = 5;

    private readonly Random _rng;
    private double _accumulator;
    private PlayerInput _input;

    public GameEngine(int seed = 2026, HighScoreTable? table = null)
    {
        _rng = new Random(seed);
        HighScores = table ?? HighScoreTable.Load();
        Castle = new Castle(1, 0);
        Room = Castle.Entrance;
    }

    public event Action<Sfx>? Sound;

    public GameState State { get; private set; } = GameState.Title;
    public double StateTime { get; private set; }
    public HighScoreTable HighScores { get; }
    public InitialsEntry? Initials { get; private set; }
    public int NewEntryIndex { get; private set; } = -1;

    public Castle Castle { get; private set; }
    public Room Room { get; private set; }
    /// <summary>The rank reached: 0 is Private. Escaping with the plans earns the next.</summary>
    public int RankIndex { get; private set; }
    public Rank Rank => Rank.All[Math.Min(RankIndex, Rank.All.Count - 1)];
    public int Castles { get; private set; }
    public int Score { get; private set; }
    public int Lives { get; private set; }
    public bool Won { get; private set; }

    // ----- the player ----------------------------------------------------------------------------

    public Vec Pos { get; set; }
    public double Facing { get; set; } = -Math.PI / 2;
    public int Health { get; private set; }
    public int Armor { get; private set; }
    public int Bullets { get; private set; }
    public int Grenades { get; private set; }
    public bool HasUniform { get; private set; }
    public bool Disguised { get; private set; }
    public bool HasPlans { get; private set; }
    public bool Running { get; private set; }
    public double Walked { get; private set; }
    public double Hurt { get; private set; }
    /// <summary>Seconds of grace after coming back from a fall.</summary>
    public double Grace { get; private set; }
    /// <summary>What is being searched, and how far through it (0 to 1).</summary>
    public object? Searching { get; private set; }
    public double SearchProgress { get; private set; }
    private double _searchTime;
    private double _fireCooldown, _grenadeCooldown;
    private Side _enteredBy = Side.South;

    public int GuardsDown { get; private set; }
    public int GuardsYielded { get; private set; }
    public int ChestsOpened { get; private set; }
    public int Alarms { get; private set; }
    public double PlayTime { get; private set; }

    public List<Bullet> Shots { get; } = [];
    public List<Grenade> Thrown { get; } = [];
    public List<Effect> Effects { get; } = [];

    /// <summary>A message across the room and how long it has been up.</summary>
    public string Banner { get; private set; } = "";
    public string Banner2 { get; private set; } = "";
    public double BannerTime { get; private set; }
    /// <summary>The last thing found or done, for the bar along the bottom.</summary>
    public string Message { get; private set; } = "";
    public double MessageTime { get; private set; }

    public bool Silent { get; set; }
    public AttractPilot? Pilot { get; private set; }
    public bool InGame => State is GameState.Playing or GameState.Attract;

    private void Play(Sfx s)
    {
        if (!Silent && State != GameState.Attract) Sound?.Invoke(s);
    }

    private void SetBanner(string a, string b = "")
    {
        Banner = a;
        Banner2 = b;
        BannerTime = 0;
    }

    private void Say(string message)
    {
        Message = message;
        MessageTime = 0;
    }

    /// <summary>The input for the next steps (presses are kept until a step uses them).</summary>
    public void SetInput(PlayerInput input)
    {
        bool fire = _input.Fire, grenade = _input.Grenade, search = _input.Search, uniform = _input.Uniform;
        _input = input;
        _input.Fire |= fire;
        _input.Grenade |= grenade;
        _input.Search |= search;
        _input.Uniform |= uniform;
    }

    public void Update(double dt)
    {
        _accumulator += Math.Min(dt, 0.25);
        while (_accumulator >= Field.Step)
        {
            _accumulator -= Field.Step;
            Step();
        }
    }

    /// <summary>One 1/60 s step.</summary>
    public void Step()
    {
        double dt = Field.Step;
        StateTime += dt;
        BannerTime += dt;
        MessageTime += dt;
        switch (State)
        {
            case GameState.Title:
                if (StateTime > TitleIdleSeconds) StartAttract();
                break;
            case GameState.Attract:
                Pilot!.Act(this, dt);
                Simulate(dt);
                if (State == GameState.Attract && StateTime > AttractSeconds) ShowHighScores(-1);
                break;
            case GameState.Playing:
                Simulate(dt);
                break;
            case GameState.Escaped:
                UpdateEffects(dt);
                if (StateTime > EscapedSeconds) NextCastle();
                break;
            case GameState.GameOver:
                UpdateEffects(dt);
                if (StateTime > 4.5)
                {
                    if (HighScores.Qualifies(Score))
                    {
                        State = GameState.EnterInitials;
                        StateTime = 0;
                        Initials = new InitialsEntry(HighScores.LastInitials);
                    }
                    else ShowHighScores(-1);
                }
                break;
            case GameState.EnterInitials:
                if (Initials is { IsDone: true } done)
                {
                    int place = HighScores.Insert(done.Initials, Score, RankIndex + 1);
                    HighScores.Save();
                    ShowHighScores(place);
                }
                break;
            case GameState.HighScores:
                if (StateTime > HighScoreSeconds) ReturnToTitle();
                break;
        }
        _input.Fire = _input.Grenade = _input.Search = _input.Uniform = false;
    }

    // ----- starting, castles and the end -----------------------------------------------------------

    public void PressStart()
    {
        switch (State)
        {
            case GameState.Title or GameState.HighScores or GameState.Attract:
                StartGame();
                break;
            case GameState.Paused:
                Resume();
                break;
        }
    }

    public void StartGame(int rank = 0)
    {
        Pilot = null;
        Begin(GameState.Playing, rank);
    }

    private void StartAttract()
    {
        Pilot = new AttractPilot();
        Begin(GameState.Attract, 0);
    }

    private void Begin(GameState state, int rank)
    {
        State = state;
        StateTime = 0;
        Score = 0;
        Lives = StartingLives;
        RankIndex = rank;
        Castles = 0;
        Won = false;
        GuardsDown = GuardsYielded = ChestsOpened = 0;
        PlayTime = 0;
        NewEntryIndex = -1;
        EnterCastle(new Castle(_rng.Next(), RankIndex));
    }

    /// <summary>Into a new castle by its gate, with a pistol, a few grenades, and nothing else.</summary>
    public void EnterCastle(Castle castle)
    {
        Castle = castle;
        Alarms = 0;
        Health = MaxHealth;
        Armor = 0;
        Bullets = Rank.Bullets;
        Grenades = Rank.Grenades;
        HasUniform = Disguised = HasPlans = false;
        Shots.Clear();
        Thrown.Clear();
        Effects.Clear();
        Searching = null;
        EnterRoom(Castle.Entrance, Side.South);
        SetBanner(Rank.Name, "FIND THE PLANS AND ESCAPE");
        Say($"THE PLANS ARE SOMEWHERE IN THIS CASTLE OF {Castle.Width * Castle.Height} ROOMS");
    }

    private void NextCastle()
    {
        State = Pilot is null ? GameState.Playing : GameState.Attract;
        StateTime = Pilot is null ? 0 : StateTime;
        EnterCastle(new Castle(_rng.Next(), RankIndex));
    }

    public void ReturnToTitle()
    {
        State = GameState.Title;
        StateTime = 0;
        Pilot = null;
        Banner = Banner2 = "";
    }

    private void ShowHighScores(int place)
    {
        State = GameState.HighScores;
        StateTime = 0;
        NewEntryIndex = place;
        Pilot = null;
        Banner = Banner2 = "";
    }

    public void Pause()
    {
        if (State == GameState.Playing) State = GameState.Paused;
    }

    public void Resume()
    {
        if (State == GameState.Paused) State = GameState.Playing;
    }

    internal void AddScore(int points) => Score += points;

    /// <summary>Out of the gate: with the plans, a promotion and a bonus; without, just another castle.</summary>
    private void Escape()
    {
        Castles++;
        if (HasPlans)
        {
            int bonus = EscapePoints * (RankIndex + 1);
            AddScore(bonus);
            if (RankIndex == Rank.All.Count - 1)
            {
                Won = true;
                Play(Sfx.Victory);
                if (State == GameState.Attract) { ShowHighScores(-1); return; }
                State = GameState.GameOver;
                StateTime = 0;
                SetBanner("THE WAR IS WON", $"THE LAST PLANS ARE HOME  +{bonus}");
                return;
            }
            RankIndex++;
            SetBanner("THE PLANS ARE OUT!", $"PROMOTED TO {Rank.Name}  +{bonus}");
        }
        else SetBanner("YOU GOT OUT", "BUT WITHOUT THE PLANS: NO PROMOTION");
        Play(Sfx.Escape);
        State = GameState.Escaped;
        StateTime = 0;
    }

    private void Captured()
    {
        Play(Sfx.GameOver);
        if (State == GameState.Attract) { ShowHighScores(-1); return; }
        State = GameState.GameOver;
        StateTime = 0;
        SetBanner("CAPTURED", $"YOU REACHED {Rank.Name}");
    }

    // ----- the rooms -----------------------------------------------------------------------------

    /// <summary>Into a room through one of its doors. Guards left fighting here a while ago have gone back to their rounds.</summary>
    private void EnterRoom(Room room, Side by)
    {
        var left = Room;
        Room = room;
        _enteredBy = by;
        Pos = Room.Entry(by);
        Facing = (new Vec(Field.Columns / 2.0, Field.Rows / 2.0) - Pos).Angle;
        Shots.Clear();
        Thrown.Clear();
        Effects.Clear();
        Searching = null;
        if (room.Away > 8)
            foreach (var g in room.Guards.Where(g => g.State is GuardState.Look or GuardState.Alert or GuardState.Yield))
                Calm(g);
        room.Away = 0;
        room.Visited = true;
        if (left != room && Message.Length > 0 && MessageTime > 3) Say("");
        Grace = Math.Max(Grace, 0.6);
    }

    private static void Calm(Guard g)
    {
        g.State = GuardState.Patrol;
        g.Target = null;
        g.Spotting = g.Covered = g.Uncovered = 0;
        g.Path.Clear();
    }

    /// <summary>Leaving by a door: into the next room, or out of the gate.</summary>
    private void CheckDoors()
    {
        Side? side = Pos.Y < 0.05 ? Side.North : Pos.Y > Field.Rows - 0.05 ? Side.South : Pos.X < 0.05 ? Side.West : Pos.X > Field.Columns - 0.05 ? Side.East : null;
        if (side is not { } s) return;
        if (Room.Gate && s == Side.South)
        {
            Escape();
            return;
        }
        if (Castle.Neighbour(Room, s) is not { } next) return;
        var from = Room;
        // Iron Guards fighting here follow, a moment later.
        foreach (var g in from.Guards.Where(g => g.Kind == GuardKind.Elite && g.State == GuardState.Alert)) g.Hunter = true;
        EnterRoom(next, Room.Opposite(s));
        Play(Sfx.Door);
    }

    // ----- the player's moves ------------------------------------------------------------------

    private void MovePlayer(double dt)
    {
        var inp = _input;
        if (inp.AimAt is { } aim) Facing = (aim - Pos).Angle;
        else if (inp.Facing is { } f) Facing = f;

        var move = new Vec(inp.MoveX, inp.MoveY);
        if (move.Length > 1) move = move.Normalized;
        if (Searching is not null)
        {
            if (move.Length > 0.3) { Searching = null; Say("SEARCH ABANDONED"); }
            else return;
        }
        Running = inp.Run && move.Length > 0.1;
        double speed = Running ? RunSpeed : SneakSpeed;
        var before = Pos;
        Pos = Slide(Room, Pos, move * (speed * dt), Radius);
        Walked += Vec.Distance(before, Pos);
        if (inp.AimAt is null && inp.Facing is null && move.Length > 0.1) Facing = move.Angle;
    }

    /// <summary>Moves a body, sliding along walls rather than stopping dead (and out through doorways).</summary>
    public static Vec Slide(Room room, Vec pos, Vec delta, double radius)
    {
        var p = pos;
        var nx = new Vec(p.X + delta.X, p.Y);
        if (Fits(room, nx, radius)) p = nx;
        var ny = new Vec(p.X, p.Y + delta.Y);
        if (Fits(room, ny, radius)) p = ny;
        return p;
    }

    /// <summary>A body of the given radius fits here: none of the tiles it overlaps blocks walking.</summary>
    public static bool Fits(Room room, Vec p, double radius)
    {
        int x0 = (int)Math.Floor(p.X - radius), x1 = (int)Math.Floor(p.X + radius);
        int y0 = (int)Math.Floor(p.Y - radius), y1 = (int)Math.Floor(p.Y + radius);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var c = new Cell(x, y);
                // Beyond the walls is open only through a doorway (the room's own, checked as we leave).
                if (!Field.Inside(c))
                {
                    if (!InDoorway(room, p)) return false;
                    continue;
                }
                if (Room.BlocksWalk(room.Tiles[x, y]) || room.ChestAt(c) is not null) return false;
            }
        return true;
    }

    private static bool InDoorway(Room room, Vec p)
    {
        foreach (var s in room.Gate ? room.Doors.Append(Side.South) : room.Doors)
        {
            bool ok = s switch
            {
                Side.North or Side.South => p.X > Room.DoorA + 0.3 && p.X < Room.DoorB + 0.7,
                _ => p.Y > Room.SideA + 0.3 && p.Y < Room.SideB + 0.7,
            };
            bool there = s switch
            {
                Side.North => p.Y < 1,
                Side.South => p.Y > Field.Rows - 1,
                Side.West => p.X < 1,
                _ => p.X > Field.Columns - 1,
            };
            if (ok && there) return true;
        }
        return false;
    }

    private void UseItems(double dt)
    {
        _fireCooldown -= dt;
        _grenadeCooldown -= dt;
        var inp = _input;
        if (inp.Uniform)
        {
            if (!HasUniform) Say("YOU HAVE NO UNIFORM");
            else
            {
                Disguised = !Disguised;
                Say(Disguised ? "IN UNIFORM: SENTRIES TAKE YOU FOR ONE OF THEIR OWN" : "OUT OF UNIFORM");
                Play(Sfx.Uniform);
            }
        }
        if (inp.Search) StartSearch();
        if (Searching is not null) return;
        if (inp.Fire && _fireCooldown <= 0)
        {
            _fireCooldown = FireCooldown;
            if (Bullets <= 0)
            {
                Play(Sfx.Empty);
                Say("OUT OF BULLETS");
            }
            else
            {
                Bullets--;
                var dir = Vec.FromAngle(Facing);
                Shots.Add(new Bullet { Pos = Pos + dir * 0.45, Velocity = dir * BulletSpeed, FromPlayer = true });
                Effects.Add(new Effect { Kind = EffectKind.Flash, Pos = Pos + dir * 0.55, Angle = Facing, Life = 0.08 });
                Play(Sfx.Shot);
                Noise(Pos, gunshot: true);
                if (Disguised) { Disguised = false; Say("THE SHOT GIVES YOU AWAY"); }
            }
        }
        if (inp.Grenade && _grenadeCooldown <= 0)
        {
            _grenadeCooldown = GrenadeCooldown;
            if (Grenades <= 0) { Play(Sfx.Empty); Say("NO GRENADES"); }
            else
            {
                Grenades--;
                var aim = inp.AimAt ?? Pos + Vec.FromAngle(Facing) * GrenadeRange;
                var d = aim - Pos;
                if (d.Length > GrenadeRange) d = d.Normalized * GrenadeRange;
                var to = Pos + d;
                // It stops short at a wall.
                var from = Pos;
                int n = Math.Max(1, (int)(d.Length / 0.2));
                for (int i = 1; i <= n; i++)
                {
                    var q = Vec.Lerp(from, to, (double)i / n);
                    if (Room.BlocksSight(Room.At(Cell.At(q)))) { to = Vec.Lerp(from, to, (double)(i - 1) / n); break; }
                }
                Thrown.Add(new Grenade { From = Pos, To = to, Flight = Math.Max(0.25, Vec.Distance(from, to) / 9) });
                Play(Sfx.Throw);
            }
        }
    }

    /// <summary>The nearest chest or guard within reach that can be searched.</summary>
    public object? SearchTarget()
    {
        object? best = null;
        double bestD = SearchReach;
        foreach (var c in Room.Chests.Where(c => !c.Opened))
        {
            double d = Vec.Distance(c.Center, Pos);
            if (d < bestD) { bestD = d; best = c; }
        }
        foreach (var g in Room.Guards.Where(g => g.Searchable))
        {
            double d = Vec.Distance(g.Pos, Pos);
            if (d < bestD) { bestD = d; best = g; }
        }
        return best;
    }

    private void StartSearch()
    {
        if (Searching is not null) return;
        var t = SearchTarget();
        if (t is null) { Say("NOTHING TO SEARCH HERE"); return; }
        Searching = t;
        SearchProgress = 0;
        _searchTime = t switch
        {
            Chest { Broken: true } => SearchBrokenSeconds,
            Chest => SearchChestSeconds,
            _ => SearchGuardSeconds,
        };
        Say(t is Chest { Broken: false } ? "PICKING THE LOCK..." : "SEARCHING...");
        Play(Sfx.Searching);
    }

    private void RunSearch(double dt)
    {
        if (Searching is null) return;
        SearchProgress += dt / _searchTime;
        if (SearchProgress < 1) return;
        var t = Searching;
        Searching = null;
        SearchProgress = 0;
        switch (t)
        {
            case Chest c:
                c.Opened = true;
                ChestsOpened++;
                Play(Sfx.Unlock);
                Take(c.Contents, c.Amount, c.Treasure, c.Center);
                break;
            case Guard g:
                g.Searched = true;
                g.Disarmed = true;
                int bullets = _rng.NextDouble() < 0.5 ? 1 + _rng.Next(3) : 0;
                bool grenade = _rng.NextDouble() < 0.1;
                if (bullets == 0 && !grenade) { Say("HIS POCKETS ARE EMPTY"); break; }
                if (bullets > 0) Take(ItemKind.Bullets, bullets, "", g.Pos);
                if (grenade) Take(ItemKind.Grenades, 1, "", g.Pos);
                break;
        }
    }

    private void Take(ItemKind kind, int amount, string treasure, Vec at)
    {
        string text;
        switch (kind)
        {
            case ItemKind.Bullets:
                Bullets += amount;
                text = $"{amount} BULLETS";
                Play(Sfx.Pickup);
                break;
            case ItemKind.Grenades:
                Grenades += amount;
                text = amount == 1 ? "A GRENADE" : $"{amount} GRENADES";
                Play(Sfx.Pickup);
                break;
            case ItemKind.Uniform:
                HasUniform = true;
                text = "A GUARD'S UNIFORM (U TO WEAR IT)";
                Play(Sfx.Uniform);
                break;
            case ItemKind.Vest:
                Armor = MaxArmor;
                text = "AN ARMOURED VEST";
                Play(Sfx.Pickup);
                break;
            case ItemKind.Plans:
                HasPlans = true;
                AddScore(PlansPoints);
                text = "THE WAR PLANS!  NOW GET OUT";
                SetBanner("THE WAR PLANS!", "NOW GET OUT OF THE GATE");
                Play(Sfx.Plans);
                break;
            case ItemKind.Treasure:
                int value = Castle.TreasureValue(treasure);
                AddScore(value);
                text = $"{treasure}  +{value}";
                Play(Sfx.Treasure);
                break;
            default:
                text = "EMPTY";
                break;
        }
        Say(text);
        Effects.Add(new Effect { Kind = EffectKind.Popup, Pos = at, Life = 1.2, Text = text.Split("  ")[0], Color = kind == ItemKind.Empty ? 0xFF8A93A6 : 0xFFFFD84A });
    }

    /// <summary>The player is hit: the vest takes it first. Out of health, a life is lost and the room starts again.</summary>
    private void HurtPlayer(int damage)
    {
        if (Grace > 0 || !InGame) return;
        Hurt = 0.3;
        while (damage-- > 0)
        {
            if (Armor > 0) Armor--;
            else Health--;
        }
        Searching = null;
        if (Health > 0) { Play(Sfx.Hurt); return; }
        Lives--;
        Play(Sfx.Die);
        if (Lives <= 0)
        {
            Health = 0;
            Captured();
            return;
        }
        Health = MaxHealth;
        Grace = 2.5;
        Pos = Room.Entry(_enteredBy);
        Shots.Clear();
        Thrown.Clear();
        foreach (var g in Room.Guards.Where(g => g.Alive))
        {
            Calm(g);
            g.Pos = g.Home;
            g.Facing = g.HomeFacing;
            g.RouteIndex = 0;
        }
        SetBanner("YOU ARE HIT!", Lives == 1 ? "LAST LIFE" : $"{Lives} LIVES LEFT");
    }

    private void Simulate(double dt)
    {
        PlayTime += dt;
        Grace = Math.Max(0, Grace - dt);
        Hurt = Math.Max(0, Hurt - dt);
        foreach (var r in Castle.All()) if (r != Room) r.Away += dt;
        MovePlayer(dt);
        UseItems(dt);
        RunSearch(dt);
        if (Running && Walked > 0.9) { Walked = 0; Noise(Pos, gunshot: false); Play(Sfx.Step); }
        else if (Walked > 1.4) Walked = 0;
        RunGuards(dt);
        MoveBullets(dt);
        MoveGrenades(dt);
        Hunt(dt);
        UpdateEffects(dt);
        if (InGame) CheckDoors();
    }

    private void UpdateEffects(double dt)
    {
        foreach (var e in Effects) e.Age += dt;
        Effects.RemoveAll(e => e.Done);
    }

    // ----- for the tests ------------------------------------------------------------------------

    public void Idle(int steps)
    {
        for (int i = 0; i < steps; i++) Step();
    }

    /// <summary>Puts the player in a room, at a point (for the tests).</summary>
    public void Teleport(Room room, Vec pos, Side by = Side.South)
    {
        EnterRoom(room, by);
        Pos = pos;
        Grace = 0;
    }

    public void Give(ItemKind kind, int amount = 1) => Take(kind, amount, "", Pos);

    public void SetHealth(int health) => Health = health;
}
