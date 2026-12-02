using AVAWolfCastle.Models;

namespace AVAWolfCastle.Engine;

/// <summary>What a tile of a room is. Tables block walking but not sight or bullets; the rest that block, block all.</summary>
public enum Tile { Floor, Wall, Cracked, Crate, Table, Pillar, Rubble }

public enum Side { North, East, South, West }

/// <summary>One room of the castle: its tiles, the doors in its walls, its chests and its guards.</summary>
public sealed class Room
{
    public const int DoorA = 14, DoorB = 15;      // the two tiles of a north or south door
    public const int SideA = 9, SideB = 10;       // the two tiles of an east or west door

    public int X { get; init; }
    public int Y { get; init; }
    public Tile[,] Tiles { get; } = new Tile[Field.Columns, Field.Rows];
    public HashSet<Side> Doors { get; } = [];
    /// <summary>The castle gate: the way out, in the south wall of the first room.</summary>
    public bool Gate { get; set; }
    public List<Chest> Chests { get; } = [];
    public List<Guard> Guards { get; } = [];
    public bool Visited { get; set; }
    /// <summary>Seconds since the player was last here.</summary>
    public double Away { get; set; }
    public string Name { get; set; } = "";

    public Tile At(Cell c) => Field.Inside(c) ? Tiles[c.X, c.Y] : Tile.Wall;
    public Chest? ChestAt(Cell c) => Chests.Find(ch => ch.Cell == c);

    public static bool BlocksWalk(Tile t) => t is Tile.Wall or Tile.Cracked or Tile.Crate or Tile.Table or Tile.Pillar;
    public static bool BlocksSight(Tile t) => t is Tile.Wall or Tile.Cracked or Tile.Crate or Tile.Pillar;

    /// <summary>Whether a tile can be walked on: open floor (or a doorway out), with no chest.</summary>
    public bool Walkable(Cell c)
    {
        if (!Field.Inside(c)) return false;
        return !BlocksWalk(Tiles[c.X, c.Y]) && ChestAt(c) is null;
    }

    /// <summary>The tile just inside a door, where someone coming through it stands.</summary>
    public static Vec Entry(Side side) => side switch
    {
        Side.North => new Vec(Field.Columns / 2.0, 1.6),
        Side.South => new Vec(Field.Columns / 2.0, Field.Rows - 1.6),
        Side.West => new Vec(1.6, Field.Rows / 2.0),
        _ => new Vec(Field.Columns - 1.6, Field.Rows / 2.0),
    };

    /// <summary>A point just outside a door: walking to it leaves the room.</summary>
    public static Vec Beyond(Side side) => side switch
    {
        Side.North => new Vec(Field.Columns / 2.0, -0.5),
        Side.South => new Vec(Field.Columns / 2.0, Field.Rows + 0.5),
        Side.West => new Vec(-0.5, Field.Rows / 2.0),
        _ => new Vec(Field.Columns + 0.5, Field.Rows / 2.0),
    };

    public static Side Opposite(Side s) => (Side)(((int)s + 2) % 4);

    public static Cell Step(Side s) => s switch
    {
        Side.North => new Cell(0, -1),
        Side.South => new Cell(0, 1),
        Side.West => new Cell(-1, 0),
        _ => new Cell(1, 0),
    };

    /// <summary>The doorway tiles of a side.</summary>
    public static IEnumerable<Cell> DoorCells(Side s) => s switch
    {
        Side.North => [new(DoorA, 0), new(DoorB, 0)],
        Side.South => [new(DoorA, Field.Rows - 1), new(DoorB, Field.Rows - 1)],
        Side.West => [new(0, SideA), new(0, SideB)],
        _ => [new(Field.Columns - 1, SideA), new(Field.Columns - 1, SideB)],
    };

    /// <summary>
    /// Whether the line between two points is clear to see (or shoot) along: no wall, crate or pillar in the way.
    /// </summary>
    public bool ClearLine(Vec a, Vec b)
    {
        double d = Vec.Distance(a, b);
        int n = Math.Max(1, (int)(d / 0.2));
        for (int i = 1; i < n; i++)
        {
            var c = Cell.At(Vec.Lerp(a, b, (double)i / n));
            if (!Field.Inside(c)) continue;
            if (BlocksSight(Tiles[c.X, c.Y])) return false;
        }
        return true;
    }

    /// <summary>A walking path over the tiles, by breadth-first search: the cells after the start, to the goal.</summary>
    public List<Cell> PathTo(Cell from, Func<Cell, bool> goal, int limit = 2000)
    {
        var prev = new Dictionary<Cell, Cell>();
        var queue = new Queue<Cell>();
        queue.Enqueue(from);
        prev[from] = from;
        while (queue.Count > 0 && prev.Count < limit)
        {
            var c = queue.Dequeue();
            if (goal(c) && c != from)
            {
                var path = new List<Cell>();
                for (var p = c; p != from; p = prev[p]) path.Add(p);
                path.Reverse();
                return path;
            }
            foreach (var n in c.Neighbours())
                if (Walkable(n) && prev.TryAdd(n, c)) queue.Enqueue(n);
        }
        return [];
    }

    public bool Reachable(Cell from, Cell to) => from == to || PathTo(from, c => c == to).Count > 0;
}

/// <summary>A castle: a grid of rooms joined by doors, with the plans in the room furthest from the gate.</summary>
public sealed class Castle
{
    public int Width { get; }
    public int Height { get; }
    public Room[,] Rooms { get; }
    public Room Entrance { get; }
    public Room PlansRoom { get; }
    public Rank Rank { get; }

    private static readonly string[] Names =
    [
        "GUARDROOM", "ARMOURY", "CHAPEL", "KITCHEN", "BARRACKS", "LIBRARY", "WINE CELLAR", "GREAT HALL", "STOREROOM",
        "MAP ROOM", "GALLERY", "WATCH ROOM", "STABLES", "TREASURY", "SMITHY", "OFFICERS' MESS", "CHART ROOM", "CISTERN",
        "TROPHY HALL", "CLOCK ROOM", "SIGNAL ROOM", "BELFRY", "COUNCIL ROOM", "VAULT",
    ];

    private static readonly (string Name, int Value)[] Treasures =
    [
        ("A GOLD GOBLET", 300), ("A SILVER CANDLESTICK", 200), ("A JEWELLED DAGGER", 500), ("A STRING OF PEARLS", 400),
        ("THE BARON'S SIGNET", 600), ("A CROWN OF STATE", 1000), ("A PURSE OF CROWNS", 250), ("AN ENAMEL EGG", 800),
    ];

    public static int TreasureValue(string name) => Treasures.FirstOrDefault(t => t.Name == name).Value;

    public Room RoomAt(int x, int y) => Rooms[x, y];

    public Room? Neighbour(Room r, Side s)
    {
        var d = Room.Step(s);
        int x = r.X + d.X, y = r.Y + d.Y;
        return x >= 0 && y >= 0 && x < Width && y < Height ? Rooms[x, y] : null;
    }

    public IEnumerable<Room> All()
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                yield return Rooms[x, y];
    }

    /// <summary>The way from one room to another, room by room: the side to leave each by.</summary>
    public List<Side> Route(Room from, Room to)
    {
        var prev = new Dictionary<Room, (Room, Side)>();
        var queue = new Queue<Room>();
        queue.Enqueue(from);
        var seen = new HashSet<Room> { from };
        while (queue.Count > 0)
        {
            var r = queue.Dequeue();
            if (r == to) break;
            foreach (var s in r.Doors)
            {
                var n = Neighbour(r, s);
                if (n is null || !seen.Add(n)) continue;
                prev[n] = (r, s);
                queue.Enqueue(n);
            }
        }
        var route = new List<Side>();
        for (var r = to; r != from && prev.TryGetValue(r, out var p); r = p.Item1) route.Add(p.Item2);
        route.Reverse();
        return route;
    }

    public Castle(int seed, int rank)
    {
        var rng = new Random(seed);
        Rank = Rank.All[Math.Clamp(rank, 0, Rank.All.Count - 1)];
        Width = Rank.Width;
        Height = Rank.Height;
        Rooms = new Room[Width, Height];
        var names = Names.OrderBy(_ => rng.Next()).ToList();
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                Rooms[x, y] = new Room { X = x, Y = y, Name = names[(y * Width + x) % names.Count] };

        Connect(rng);
        Entrance = Rooms[rng.Next(Width), Height - 1];
        Entrance.Gate = true;
        Entrance.Name = "GATEHOUSE";
        // The plans lie in the room furthest from the gate.
        PlansRoom = All().OrderByDescending(r => Route(Entrance, r).Count).ThenBy(_ => rng.Next()).First();

        foreach (var r in All()) Build(r, rng);
        Stock(rng);
        foreach (var r in All().Where(r => r != Entrance)) Garrison(r, rng);
    }

    /// <summary>A maze of doors over the grid of rooms (every room reachable), with a few more doors making loops.</summary>
    private void Connect(Random rng)
    {
        var seen = new HashSet<Room>();
        var stack = new Stack<Room>();
        var start = Rooms[0, 0];
        stack.Push(start);
        seen.Add(start);
        while (stack.Count > 0)
        {
            var r = stack.Peek();
            var options = Enum.GetValues<Side>().Where(s => Neighbour(r, s) is { } n && !seen.Contains(n)).ToList();
            if (options.Count == 0)
            {
                stack.Pop();
                continue;
            }
            var side = options[rng.Next(options.Count)];
            var next = Neighbour(r, side)!;
            Join(r, side);
            seen.Add(next);
            stack.Push(next);
        }
        foreach (var r in All())
            foreach (var s in new[] { Side.East, Side.South })
                if (Neighbour(r, s) is not null && !r.Doors.Contains(s) && rng.NextDouble() < 0.3) Join(r, s);
    }

    private void Join(Room r, Side s)
    {
        r.Doors.Add(s);
        Neighbour(r, s)!.Doors.Add(Room.Opposite(s));
    }

    /// <summary>The room's walls and doors, then furniture: pillars, partitions, crates and tables, never cutting it in two.</summary>
    private void Build(Room r, Random rng)
    {
        var t = r.Tiles;
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
                t[x, y] = x == 0 || y == 0 || x == Field.Columns - 1 || y == Field.Rows - 1 ? Tile.Wall : Tile.Floor;
        foreach (var s in r.Doors) foreach (var c in Room.DoorCells(s)) t[c.X, c.Y] = Tile.Floor;
        if (r.Gate) foreach (var c in Room.DoorCells(Side.South)) t[c.X, c.Y] = Tile.Floor;

        int features = r.Gate ? 1 : 2 + rng.Next(2);
        for (int f = 0; f < features; f++)
        {
            var before = (Tile[,])t.Clone();
            switch (rng.Next(5))
            {
                case 0:     // a hall of pillars
                    for (int x = 5; x < Field.Columns - 4; x += 6)
                        foreach (int y in new[] { 5, Field.Rows - 6 })
                            t[x, y] = Tile.Pillar;
                    break;
                case 1:     // a partition wall, with a way through and perhaps a cracked stretch
                    bool across = rng.Next(2) == 0;
                    int at = across ? 5 + rng.Next(Field.Rows - 10) : 6 + rng.Next(Field.Columns - 12);
                    int len = across ? Field.Columns : Field.Rows;
                    int gap = 3 + rng.Next(len - 8);
                    int crack = rng.NextDouble() < 0.6 ? 3 + rng.Next(len - 8) : -10;
                    for (int i = 2; i < len - 2; i++)
                    {
                        if (Math.Abs(i - gap) <= 1) continue;
                        var c = across ? new Cell(i, at) : new Cell(at, i);
                        t[c.X, c.Y] = Math.Abs(i - crack) <= 1 ? Tile.Cracked : Tile.Wall;
                    }
                    break;
                case 2:     // stacked crates
                    for (int n = 0; n < 3; n++)
                    {
                        int cx = 3 + rng.Next(Field.Columns - 8), cy = 3 + rng.Next(Field.Rows - 7);
                        int w = 1 + rng.Next(3), h = 1 + rng.Next(2);
                        for (int y = cy; y < cy + h; y++) for (int x = cx; x < cx + w; x++) t[x, y] = Tile.Crate;
                    }
                    break;
                case 3:     // long tables
                    int rows = 2 + rng.Next(2);
                    for (int n = 0; n < rows; n++)
                    {
                        int ty = 4 + n * (Field.Rows - 8) / Math.Max(1, rows - 1);
                        int tx = 5 + rng.Next(4), tl = 8 + rng.Next(8);
                        for (int x = tx; x < Math.Min(Field.Columns - 4, tx + tl); x++) t[x, ty] = Tile.Table;
                    }
                    break;
                default:    // a few lone pillars and crates
                    for (int n = 0; n < 5; n++)
                        t[3 + rng.Next(Field.Columns - 6), 3 + rng.Next(Field.Rows - 6)] = rng.Next(2) == 0 ? Tile.Pillar : Tile.Crate;
                    break;
            }
            // Keep doorways clear and every open tile joined to every door; otherwise take the feature back.
            foreach (var s in r.Gate ? r.Doors.Append(Side.South) : r.Doors) ClearApproach(t, s);
            if (!Connected(r)) Array.Copy(before, t, before.Length);
        }
    }

    private static void ClearApproach(Tile[,] t, Side s)
    {
        var st = Room.Step(s);
        foreach (var d in Room.DoorCells(s))
            for (int k = 1; k <= 2; k++)
            {
                var c = new Cell(d.X - st.X * k, d.Y - st.Y * k);
                if (c.X > 0 && c.Y > 0 && c.X < Field.Columns - 1 && c.Y < Field.Rows - 1) t[c.X, c.Y] = Tile.Floor;
            }
    }

    /// <summary>Every walkable tile can reach every other (so every door, chest and guard post is in reach).</summary>
    private static bool Connected(Room r)
    {
        Cell? start = null;
        int open = 0;
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
                if (r.Walkable(new Cell(x, y)))
                {
                    open++;
                    start ??= new Cell(x, y);
                }
        if (start is null) return false;
        var seen = new HashSet<Cell> { start.Value };
        var queue = new Queue<Cell>(seen);
        while (queue.Count > 0)
            foreach (var n in queue.Dequeue().Neighbours())
                if (r.Walkable(n) && seen.Add(n)) queue.Enqueue(n);
        return seen.Count == open;
    }

    /// <summary>
    /// Chests: one with the plans, one with a uniform, one with a vest, and the rest with bullets, grenades,
    /// treasure, or nothing. A chest never cuts a room in two.
    /// </summary>
    private void Stock(Random rng)
    {
        var others = All().Where(r => r != Entrance && r != PlansRoom).OrderBy(_ => rng.Next()).ToList();
        Place(PlansRoom, ItemKind.Plans, 1, rng);
        Place(others[0], ItemKind.Uniform, 1, rng);
        Place(others[Math.Min(1, others.Count - 1)], ItemKind.Vest, 2, rng);
        foreach (var r in All())
        {
            int count = r == Entrance ? 1 : 1 + rng.Next(2);
            for (int i = 0; i < count; i++)
            {
                int roll = rng.Next(100);
                if (r == Entrance) Place(r, ItemKind.Bullets, 4, rng);
                else if (roll < 32) Place(r, ItemKind.Bullets, 2 + rng.Next(4), rng);
                else if (roll < 46) Place(r, ItemKind.Grenades, 1 + rng.Next(2), rng);
                else if (roll < 74)
                {
                    var (name, _) = Treasures[rng.Next(Treasures.Length)];
                    Place(r, ItemKind.Treasure, 1, rng, name);
                }
                else Place(r, ItemKind.Empty, 0, rng);
            }
        }
    }

    private static void Place(Room r, ItemKind kind, int amount, Random rng, string treasure = "")
    {
        for (int tries = 0; tries < 200; tries++)
        {
            var c = new Cell(2 + rng.Next(Field.Columns - 4), 2 + rng.Next(Field.Rows - 4));
            if (!r.Walkable(c)) continue;
            // Against something (a wall or furniture), away from the doors, and not beside another chest.
            if (!c.Neighbours().Any(n => Room.BlocksWalk(r.At(n)))) continue;
            if (NearDoor(c)) continue;
            if (r.Chests.Any(ch => Math.Abs(ch.Cell.X - c.X) <= 1 && Math.Abs(ch.Cell.Y - c.Y) <= 1)) continue;
            var chest = new Chest { Cell = c, Contents = kind, Amount = amount, Treasure = treasure };
            r.Chests.Add(chest);
            if (Connected(r)) return;
            r.Chests.Remove(chest);
        }
    }

    private static bool NearDoor(Cell c) =>
        Enum.GetValues<Side>().Any(s => Room.DoorCells(s).Any(d => Math.Abs(d.X - c.X) + Math.Abs(d.Y - c.Y) <= 4));

    /// <summary>Guards: sentries (and, in later castles, Iron Guards) walking rounds or standing watch.</summary>
    private void Garrison(Room r, Random rng)
    {
        int n = Rank.MinSentries + rng.Next(Rank.MaxSentries - Rank.MinSentries + 1);
        for (int i = 0; i < n; i++)
        {
            var kind = rng.NextDouble() < Rank.EliteChance ? GuardKind.Elite : GuardKind.Sentry;
            Cell? post = null;
            for (int tries = 0; tries < 200 && post is null; tries++)
            {
                var c = new Cell(3 + rng.Next(Field.Columns - 6), 3 + rng.Next(Field.Rows - 6));
                if (!r.Walkable(c) || NearDoor(c) && !r.Gate) continue;
                if (Enum.GetValues<Side>().Any(s => Vec.Distance(Room.Entry(s), c.Center) < 7)) continue;
                if (r.Guards.Any(g => Vec.Distance(g.Pos, c.Center) < 3)) continue;
                post = c;
            }
            if (post is not { } p) continue;
            var route = new List<Vec> { p.Center };
            if (rng.NextDouble() < 0.6)
                for (int k = 0; k < 1 + rng.Next(2); k++)
                    for (int tries = 0; tries < 50; tries++)
                    {
                        var c = new Cell(2 + rng.Next(Field.Columns - 4), 2 + rng.Next(Field.Rows - 4));
                        if (r.Walkable(c) && Vec.Distance(c.Center, route[^1]) > 4 && r.Reachable(p, c)) { route.Add(c.Center); break; }
                    }
            double facing = rng.NextDouble() * Math.PI * 2;
            var spec = GuardSpec.All[kind];
            r.Guards.Add(new Guard
            {
                Kind = kind, Pos = p.Center, Home = p.Center, Facing = facing, HomeFacing = facing, Health = spec.Health,
                Route = route, Craven = kind == GuardKind.Sentry && rng.NextDouble() < 0.5,
            });
        }
    }
}
