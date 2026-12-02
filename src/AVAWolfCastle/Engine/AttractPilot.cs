using AVAWolfCastle.Models;

namespace AVAWolfCastle.Engine;

/// <summary>
/// The computer player, for the demonstration, the tests' long games and the balance probe. In each room it deals
/// with the guards it can see (a gun levelled at an unwary sentry, bullets for the rest, a grenade when the bullets
/// run out), searches the fallen and the chests, then makes for the nearest room it hasn't seen; with the plans, for
/// the gate.
/// </summary>
public sealed class AttractPilot
{
    private List<Cell> _path = [];
    private Cell? _goal;
    private double _replan;
    private Guard? _threat;
    private double _threatTime;

    public void Act(GameEngine g, double dt)
    {
        if (!g.InGame) return;
        _replan -= dt;
        var input = new PlayerInput();
        if (g.Searching is not null)
        {
            g.SetInput(input);
            return;
        }
        var room = g.Room;

        // Guards in sight first: shoot those already fighting, cow unwary sentries with a levelled gun.
        if (_threat is { } held && (!held.Alive || held.State == GuardState.Yield || !room.Guards.Contains(held) || _threatTime > 2.5)) _threat = null;
        var seen = room.Guards.Where(x => x.Alive && x.State != GuardState.Yield && room.ClearLine(g.Pos, x.Pos)
                && (x.State == GuardState.Alert || Vec.Distance(x.Pos, g.Pos) < 8)).ToList();
        var threat = seen.OrderBy(x => x.State == GuardState.Alert ? 0 : 1).ThenBy(x => Vec.Distance(x.Pos, g.Pos)).FirstOrDefault();
        if (threat is not null && (_threat is null || _threat.State != GuardState.Alert && threat.State == GuardState.Alert)) { _threat = threat; _threatTime = 0; }
        if (_threat is not null && seen.Contains(_threat)) _threatTime = 0;
        else _threatTime += dt;
        if (_threat is { } t)
        {
            double d = Vec.Distance(t.Pos, g.Pos);
            // Lead a moving guard: where he will be when the bullet gets there.
            var vel = _seen.TryGetValue(t, out var was) ? (t.Pos - was) * (1 / dt) : new Vec(0, 0);
            input.AimAt = t.Pos + vel * (d / GameEngine.BulletSpeed);
            bool cowable = t.Kind == GuardKind.Sentry && t.State != GuardState.Alert && g.Bullets > 0;
            if (!seen.Contains(t)) MoveAlong(g, ref input, Cell.At(t.Pos));
            else if (cowable)
            {
                if (d > GameEngine.YieldRange - 0.8) MoveAlong(g, ref input, Cell.At(t.Pos));
            }
            else if (g.Bullets > 0) input.Fire = true;
            else if (g.Grenades > 0 && d < GameEngine.GrenadeRange) input.Grenade = true;
            else Leave(g, ref input, room.Doors.OrderByDescending(x => Vec.Distance(Room.Entry(x), t.Pos) - Vec.Distance(Room.Entry(x), g.Pos) * 0.5).First());
            Remember(room);
            g.SetInput(input);
            return;
        }
        Remember(room);

        // Then anything to search: the fallen, the surrendered, and the chests.
        Vec? search = room.Guards.Where(x => x.Searchable).Select(x => (Vec?)x.Pos)
            .Concat(room.Chests.Where(c => !c.Opened).Select(c => (Vec?)c.Center))
            .OrderBy(p => Vec.Distance(p!.Value, g.Pos)).FirstOrDefault();
        if (search is { } s)
        {
            if (Vec.Distance(s, g.Pos) < GameEngine.SearchReach - 0.15)
            {
                // Keep a gun on anyone with his hands up while going through his pockets.
                input.Search = true;
            }
            else
            {
                var cell = Cell.At(s);
                MoveAlong(g, ref input, room.Walkable(cell) ? cell : cell.Neighbours().Where(room.Walkable).OrderBy(c => Vec.Distance(c.Center, g.Pos)).FirstOrDefault(cell));
            }
            var yielded = room.Guards.FirstOrDefault(x => x.State == GuardState.Yield);
            if (yielded is not null) input.AimAt = yielded.Pos;
            g.SetInput(input);
            return;
        }

        // Then on: to the gate with the plans, or to the nearest room not yet seen.
        Side? way = null;
        if (g.HasPlans)
            way = room == g.Castle.Entrance ? Side.South : g.Castle.Route(room, g.Castle.Entrance).FirstOrDefault();
        else
        {
            var target = g.Castle.All().Where(r => !r.Visited).OrderBy(r => g.Castle.Route(room, r).Count).FirstOrDefault()
                ?? g.Castle.PlansRoom;
            if (target != room) way = g.Castle.Route(room, target).FirstOrDefault();
        }
        if (way is { } side) Leave(g, ref input, side);
        g.SetInput(input);
    }

    private readonly Dictionary<Guard, Vec> _seen = [];

    private void Remember(Room room)
    {
        _seen.Clear();
        foreach (var x in room.Guards) _seen[x] = x.Pos;
    }

    /// <summary>Out through a door: along a path to the doorway, then straight on through it.</summary>
    private void Leave(GameEngine g, ref PlayerInput input, Side side)
    {
        var door = Room.DoorCells(side).OrderBy(c => Vec.Distance(c.Center, g.Pos)).First();
        if (Vec.Distance(door.Center, g.Pos) < 1.2)
        {
            var out_ = (Room.Beyond(side) - g.Pos).Normalized;
            input.MoveX = out_.X;
            input.MoveY = out_.Y;
        }
        else MoveAlong(g, ref input, door);
    }

    private void MoveAlong(GameEngine g, ref PlayerInput input, Cell goal)
    {
        var here = Cell.At(g.Pos);
        if (_goal != goal || _replan <= 0 || _path.Count == 0)
        {
            _goal = goal;
            _replan = 0.5;
            _path = g.Room.PathTo(here, c => c == goal);
        }
        while (_path.Count > 0 && Vec.Distance(_path[0].Center, g.Pos) < 0.2) _path.RemoveAt(0);
        var to = _path.Count > 0 ? _path[0].Center : goal.Center;
        var d = to - g.Pos;
        if (d.Length < 0.05) return;
        var n = d.Normalized;
        input.MoveX = n.X;
        input.MoveY = n.Y;
    }
}
