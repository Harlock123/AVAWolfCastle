using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using AVAWolfCastle.Engine;
using AVAWolfCastle.Models;
using TileKind = AVAWolfCastle.Engine.Tile;

namespace AVAWolfCastle.Views;

public sealed partial class GameCanvas
{
    private static readonly Dictionary<uint, IBrush> BrushCache = [];
    private static readonly Dictionary<(uint, double), IPen> PenCache = [];
    private static readonly Typeface Retro = new(new FontFamily("avares://AVAWolfCastle/Assets/Fonts#VT323"));

    private static IBrush Brush(uint argb)
    {
        if (!BrushCache.TryGetValue(argb, out var b))
            BrushCache[argb] = b = new ImmutableSolidColorBrush(Color.FromUInt32(argb));
        return b;
    }

    private static IPen Pen(uint argb, double width)
    {
        if (!PenCache.TryGetValue((argb, width), out var p))
            PenCache[(argb, width)] = p = new ImmutablePen((IImmutableBrush)Brush(argb), width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        return p;
    }

    private static uint Alpha(uint argb, double a) => ((uint)Math.Clamp(a * 255, 0, 255) << 24) | (argb & 0xFFFFFF);

    private static readonly IBrush White = Brush(0xFFF2F2F2);
    private static readonly IBrush Gold = Brush(0xFFFFD84A);
    private static readonly IBrush Red = Brush(0xFFFF4A4A);
    private static readonly IBrush Green = Brush(0xFF6CF07A);
    private static readonly IBrush Cyan = Brush(0xFF5CE1FF);
    private static readonly IBrush Dim = Brush(0xFF8A93A6);
    private static readonly IBrush Panel = Brush(0xFF15131A);

    private const uint Floor1 = 0xFF3B3631, Floor2 = 0xFF413B35, Mortar = 0xFF2C2824;
    private const uint WallFace = 0xFF5E5852, WallTop = 0xFF7A736B, WallDark = 0xFF2A2622;
    private const uint SentryCoat = 0xFF6E7A5C, SentryHelm = 0xFF4E5842;
    private const uint EliteCoat = 0xFF23232A, EliteHelm = 0xFF111116, EliteTrim = 0xFFB83030;
    private const uint AgentCoat = 0xFF3C6E9E, AgentHead = 0xFFE0B890;

    private static Point P(Vec v) => ToScreen(v);
    private static Rect CellRect(int x, int y) => new(FieldX + x * Tile, FieldY + y * Tile, Tile, Tile);

    private void DrawScreen(DrawingContext dc)
    {
        dc.FillRectangle(Brush(0xFF0A090C), new Rect(0, 0, ScreenWidth, ScreenHeight));
        var g = Engine;
        DrawRoom(dc, g.Room);
        switch (g.State)
        {
            case GameState.Title:
                DrawTitle(dc);
                return;
            case GameState.HighScores:
                DrawHighScores(dc);
                return;
        }
        DrawHud(dc);
        DrawFooter(dc);
        DrawBanner(dc);
        if (g.State == GameState.Paused) Overlay(dc, "PAUSED", "ANY KEY TO GO ON   ESC QUITS");
        if (g.State == GameState.Attract) DrawAttractCaption(dc);
        if (g.State == GameState.EnterInitials) DrawInitials(dc);
    }

    // ----- the room ------------------------------------------------------------------------------

    private void DrawRoom(DrawingContext dc, Room room)
    {
        var g = Engine;
        using var clip = dc.PushClip(FieldRect);
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
                DrawTile(dc, room, x, y);
        DrawDoors(dc, room);
        foreach (var c in room.Chests) DrawChest(dc, c);
        bool playing = g.State != GameState.Title && g.State != GameState.HighScores;
        if (playing)
            foreach (var gd in room.Guards.Where(x => x.Alive && x.State != GuardState.Yield)) DrawCone(dc, room, gd);
        foreach (var gd in room.Guards.Where(x => x.State == GuardState.Dead)) DrawGuard(dc, gd);
        foreach (var gd in room.Guards.Where(x => x.Alive)) DrawGuard(dc, gd);
        if (!playing) return;
        if (g.State is not (GameState.Escaped) || g.StateTime < 0.2) DrawPlayer(dc);
        foreach (var gr in g.Thrown) DrawGrenade(dc, gr);
        foreach (var b in g.Shots)
        {
            var dir = b.Velocity.Normalized;
            dc.DrawLine(Pen(b.FromPlayer ? 0xFFFFF0A0 : 0xFFFFB060, 2.5), P(b.Pos), P(b.Pos - dir * 0.35));
        }
        foreach (var e in g.Effects) DrawEffect(dc, e);
        if (g.Searching is not null && g.InGame)
        {
            var at = P(g.Pos) + new Point(-20, -28);
            dc.FillRectangle(Brush(0xCC000000), new Rect(at.X - 2, at.Y - 2, 44, 9));
            dc.FillRectangle(Gold, new Rect(at.X, at.Y, 40 * Math.Clamp(g.SearchProgress, 0, 1), 5));
        }
    }

    private static void DrawTile(DrawingContext dc, Room room, int x, int y)
    {
        var r = CellRect(x, y);
        var t = room.Tiles[x, y];
        if (t is TileKind.Wall or TileKind.Cracked)
        {
            dc.FillRectangle(Brush(WallDark), r);
            dc.FillRectangle(Brush(WallFace), r.Deflate(new Thickness(1, 1, 1, 3)));
            dc.FillRectangle(Brush(WallTop), new Rect(r.X + 1, r.Y + 1, Tile - 2, 4));
            // Coursed stone: a mortar line and staggered joints.
            dc.FillRectangle(Brush(WallDark), new Rect(r.X, r.Y + 15, Tile, 2));
            double j = y % 2 == 0 ? 10 : 22;
            dc.FillRectangle(Brush(WallDark), new Rect(r.X + j, r.Y + 5, 2, 10));
            dc.FillRectangle(Brush(WallDark), new Rect(r.X + (j + 12) % 32, r.Y + 17, 2, 12));
            if (t == TileKind.Cracked)
            {
                var pen = Pen(0xFF15120F, 2);
                dc.DrawLine(pen, r.TopLeft + new Point(6, 4), r.Center + new Point(-2, 2));
                dc.DrawLine(pen, r.Center + new Point(-2, 2), r.BottomRight + new Point(-8, -5));
                dc.DrawLine(pen, r.Center + new Point(-2, 2), r.TopRight + new Point(-6, 9));
            }
            // A banner of the regime here and there on the north wall: a gold crown on red.
            if (y == 0 && x % 7 == 3 && room.Tiles[x, 1] != TileKind.Wall)
            {
                dc.FillRectangle(Brush(0xFF8A1E1E), new Rect(r.X + 7, r.Y + 6, 18, 26));
                dc.DrawGeometry(Brush(0xFF8A1E1E), null, Poly(new Point(r.X + 7, r.Y + 32), new Point(r.X + 16, r.Y + 38), new Point(r.X + 25, r.Y + 32)));
                dc.DrawGeometry(Brush(0xFFE0B040), null, Poly(new Point(r.X + 10, r.Y + 22), new Point(r.X + 11, r.Y + 14), new Point(r.X + 14, r.Y + 18),
                    new Point(r.X + 16, r.Y + 12), new Point(r.X + 18, r.Y + 18), new Point(r.X + 21, r.Y + 14), new Point(r.X + 22, r.Y + 22)));
            }
            return;
        }
        // Flagstones.
        dc.FillRectangle(Brush(Mortar), r);
        dc.FillRectangle(Brush((x * 3 + y * 5) % 4 == 0 ? Floor2 : Floor1), r.Deflate(1));
        switch (t)
        {
            case TileKind.Rubble:
                foreach (var (dx, dy, s) in new[] { (6, 8, 5), (18, 6, 4), (12, 18, 6), (24, 22, 4), (5, 24, 3) })
                    dc.FillRectangle(Brush(0xFF6A645C), new Rect(r.X + dx, r.Y + dy, s, s));
                break;
            case TileKind.Crate:
                var cr = r.Deflate(2);
                dc.FillRectangle(Brush(0xFF4A321A), cr);
                dc.FillRectangle(Brush(0xFF86603A), cr.Deflate(2));
                dc.DrawLine(Pen(0xFF4A321A, 2.5), cr.TopLeft + new Point(3, 3), cr.BottomRight - new Point(3, 3));
                dc.DrawLine(Pen(0xFF4A321A, 2.5), cr.TopRight + new Point(-3, 3), cr.BottomLeft + new Point(3, -3));
                break;
            case TileKind.Table:
                bool left = x > 0 && room.Tiles[x - 1, y] == TileKind.Table, right = x < Field.Columns - 1 && room.Tiles[x + 1, y] == TileKind.Table;
                var tr = new Rect(r.X + (left ? 0 : 3), r.Y + 5, Tile - (left ? 0 : 3) - (right ? 0 : 3), Tile - 10);
                dc.FillRectangle(Brush(0xFF3A2414), tr);
                dc.FillRectangle(Brush(0xFF7A4E2A), tr.Deflate(new Thickness(0, 1, 0, 3)));
                if ((x + y) % 3 == 0) dc.DrawEllipse(Brush(0xFFB8B0A0), null, r.Center, 4, 3);
                break;
            case TileKind.Pillar:
                dc.DrawEllipse(Brush(0x55000000), null, r.Center + new Point(2, 3), 14, 14);
                dc.DrawEllipse(Brush(0xFF6E6860), null, r.Center, 14, 14);
                dc.DrawEllipse(Brush(0xFF8E877E), null, r.Center - new Point(2, 2), 10, 10);
                break;
        }
    }

    private void DrawDoors(DrawingContext dc, Room room)
    {
        foreach (var s in room.Doors)
            foreach (var c in Room.DoorCells(s))
            {
                var r = CellRect(c.X, c.Y);
                dc.FillRectangle(Brush(0xFF1A1714), r);
                dc.FillRectangle(Brush(0xFF2E2924), r.Deflate(3));
            }
        if (!room.Gate) return;
        // The gate: a portcullis, raised, with daylight beyond; it glows once the plans are in hand.
        bool lit = Engine.HasPlans && _clock % 0.8 < 0.5;
        foreach (var c in Room.DoorCells(Side.South))
        {
            var r = CellRect(c.X, c.Y);
            dc.FillRectangle(Brush(lit ? 0xFF4A7A3A : 0xFF3A5030), r);
            for (int i = 0; i < 4; i++) dc.FillRectangle(Brush(0xFF2A2420), new Rect(r.X + 3 + i * 8, r.Y, 2, 8));
        }
        var mid = CellRect(Room.DoorA, Field.Rows - 1);
        Text(dc, "GATE", new Point(mid.Right, mid.Y + 22), 18, lit ? Green : Dim, center: true);
    }

    private void DrawChest(DrawingContext dc, Chest c)
    {
        var r = CellRect(c.Cell.X, c.Cell.Y).Deflate(new Thickness(3, 6, 3, 4));
        dc.FillRectangle(Brush(0x66000000), r.Translate(new Vector(2, 3)));
        dc.FillRectangle(Brush(0xFF3A2410), r);
        if (c.Opened)
        {
            dc.FillRectangle(Brush(0xFF120C08), r.Deflate(3));
            dc.FillRectangle(Brush(0xFF6A4628), new Rect(r.X, r.Y - 7, r.Width, 6));
            return;
        }
        dc.FillRectangle(Brush(0xFF8A5A30), r.Deflate(2));
        dc.FillRectangle(Brush(0xFF5A5A62), new Rect(r.X + 5, r.Y, 3, r.Height));
        dc.FillRectangle(Brush(0xFF5A5A62), new Rect(r.Right - 8, r.Y, 3, r.Height));
        dc.FillRectangle(Brush(0xFF3A2410), new Rect(r.X, r.Y + 7, r.Width, 2));
        if (!c.Broken) dc.FillRectangle(Brush(0xFFE0B040), new Rect(r.Center.X - 3, r.Y + 6, 6, 7));
        else dc.DrawLine(Pen(0xFFE0B040, 1.5), new Point(r.Center.X - 3, r.Y + 10), new Point(r.Center.X + 4, r.Y + 6));
    }

    /// <summary>What a guard can see: a fan of rays from him that stop at the first wall, crate or pillar.</summary>
    private void DrawCone(DrawingContext dc, Room room, Guard g)
    {
        bool alert = g.State == GuardState.Alert;
        double range = g.Spec.Sight, half = Guard.ViewHalfAngle;
        uint col = alert ? 0xFFFF3030 : g.State == GuardState.Look || g.Spotting > 0 ? 0xFFFF9A30 : 0xFFFFF0A0;
        var pts = new List<Point> { P(g.Pos) };
        const int rays = 20;
        for (int i = 0; i <= rays; i++)
        {
            double a = g.Facing - half + 2 * half * i / rays;
            var dir = Vec.FromAngle(a);
            double reach = range;
            for (double t = 0.3; t <= range; t += 0.25)
            {
                var c = Cell.At(g.Pos + dir * t);
                if (!Field.Inside(c) || Room.BlocksSight(room.Tiles[c.X, c.Y])) { reach = t; break; }
            }
            pts.Add(P(g.Pos + dir * reach));
        }
        dc.DrawGeometry(Brush(Alpha(col, alert ? 0.16 : 0.12)), null, Poly([.. pts]));
    }

    private void DrawGuard(DrawingContext dc, Guard g)
    {
        var p = P(g.Pos);
        bool elite = g.Kind == GuardKind.Elite;
        uint coat = g.Hit > 0 ? 0xFFFFFFFF : elite ? EliteCoat : SentryCoat;
        if (g.State == GuardState.Dead)
        {
            // Fallen: lying along the way he faced.
            var d = Vec.FromAngle(g.Facing);
            var sd = new Vec(-d.Y, d.X);
            var q = new Point(d.X * 8, d.Y * 8);
            uint body = elite ? 0xFF1A1A20 : 0xFF525C44;
            dc.DrawLine(Pen(0xFF101010, 15), p - q, p + q);
            dc.DrawLine(Pen(body, 12), p - q, p + q);
            // Arms flung out, the helmet at the head end, the gun dropped beside him.
            dc.DrawLine(Pen(body, 4), p + q * 0.6, p + q * 0.6 + new Point(sd.X * 11, sd.Y * 11));
            dc.DrawLine(Pen(body, 4), p + q * 0.6, p + q * 0.6 - new Point(sd.X * 10 - d.X * 5, sd.Y * 10 - d.Y * 5));
            dc.DrawEllipse(Brush(elite ? EliteHelm : SentryHelm), Pen(0xFF101010, 1), p + q * 1.35, 6.5, 6.5);
            if (!g.Disarmed)
                dc.DrawLine(Pen(0xFF101014, 3.5), p + new Point(sd.X * 16, sd.Y * 16), p + new Point(sd.X * 16 + d.X * 11, sd.Y * 16 + d.Y * 11));
            if (!g.Searched && _clock % 1.2 < 0.6) dc.DrawEllipse(Gold, null, p + new Point(0, -12), 2, 2);
            return;
        }
        dc.DrawEllipse(Brush(0x66000000), null, p + new Point(2, 3), 12, 12);
        var f = Vec.FromAngle(g.Facing);
        var side = new Vec(-f.Y, f.X);
        double bob = Math.Sin(g.Step * 8) * 1.5;
        // Shoulders, then the gun, then the helmet.
        dc.DrawEllipse(Brush(coat), Pen(0xFF101010, 1.5), p, 12, 12);
        if (elite) dc.DrawEllipse(null, Pen(EliteTrim, 2), p, 9, 9);
        if (g.State == GuardState.Yield)
        {
            // Hands up.
            foreach (int k in new[] { -1, 1 })
            {
                var hand = p + new Point(side.X * 12 * k, side.Y * 12 * k) + new Point(0, -6);
                dc.DrawEllipse(Brush(AgentHead), Pen(0xFF101010, 1), hand, 3.5, 3.5);
            }
        }
        else if (!g.Disarmed)
        {
            var gunBase = p + new Point(f.X * 6 + side.X * 5, f.Y * 6 + side.Y * 5);
            dc.DrawLine(Pen(0xFF101014, 4), gunBase, gunBase + new Point(f.X * (13 + bob), f.Y * (13 + bob)));
        }
        dc.DrawEllipse(Brush(elite ? EliteHelm : SentryHelm), Pen(0xFF101010, 1), p + new Point(f.X * 1.5, f.Y * 1.5), 7.5, 7.5);
        if (elite) dc.DrawLine(Pen(EliteTrim, 2), p + new Point(-f.X * 6, -f.Y * 6), p + new Point(f.X * 4, f.Y * 4));
        if (g.State == GuardState.Look || (g.Spotting > 0 && g.State == GuardState.Patrol))
            Text(dc, "?", p + new Point(0, -24), 26, Brush(0xFFFF9A30), center: true);
        else if (g.State == GuardState.Alert)
            Text(dc, "!", p + new Point(0, -24), 26, Red, center: true);
    }

    private void DrawPlayer(DrawingContext dc)
    {
        var g = Engine;
        if (g.Grace > 0 && _clock % 0.2 < 0.1) return;
        var p = P(g.Pos);
        var f = Vec.FromAngle(g.Facing);
        var side = new Vec(-f.Y, f.X);
        uint coat = g.Hurt > 0 ? 0xFFFF6060 : g.Disguised ? SentryCoat : AgentCoat;
        dc.DrawEllipse(Brush(0x66000000), null, p + new Point(2, 3), 12, 12);
        var gunBase = p + new Point(f.X * 6 + side.X * 5, f.Y * 6 + side.Y * 5);
        dc.DrawLine(Pen(0xFF101014, 4), gunBase, gunBase + new Point(f.X * 14, f.Y * 14));
        dc.DrawEllipse(Brush(coat), Pen(g.Disguised ? 0xFF5CB8FF : 0xFF101010, g.Disguised ? 2.5 : 1.5), p, 12, 12);
        if (g.Disguised) dc.DrawEllipse(Brush(SentryHelm), Pen(0xFF101010, 1), p + new Point(f.X * 1.5, f.Y * 1.5), 7.5, 7.5);
        else
        {
            dc.DrawEllipse(Brush(AgentHead), Pen(0xFF101010, 1), p + new Point(f.X * 1.5, f.Y * 1.5), 7, 7);
            dc.DrawEllipse(Brush(0xFF4A3020), null, p + new Point(-f.X * 2, -f.Y * 2), 5.5, 5.5);
        }
        if (g.HasPlans) dc.FillRectangle(Brush(0xFFF0E8C8), new Rect(p.X - side.X * 10 - 4, p.Y - side.Y * 10 - 3, 8, 6));
        // Where the gun points: a faint line, gold when it would make a sentry give up.
        var covered = g.Room.Guards.Any(x => x.Kind == GuardKind.Sentry && x.Alive && x.State != GuardState.Yield && g.Covers(x));
        dc.DrawLine(Pen(covered ? 0x99FFD84A : 0x33FFFFFF, 1), p + new Point(f.X * 20, f.Y * 20), p + new Point(f.X * 90, f.Y * 90));
    }

    private static void DrawGrenade(DrawingContext dc, Grenade gr)
    {
        var ground = P(gr.Pos);
        dc.DrawEllipse(Brush(0x66000000), null, ground, 4, 2.5);
        var up = ground - new Point(0, gr.Height * Tile);
        dc.DrawEllipse(Brush(0xFF3A4A2A), Pen(0xFF101010, 1), up, 5, 5);
        if (gr.Age > Grenade.Fuse - 0.5 && gr.Age % 0.12 < 0.06) dc.DrawEllipse(Brush(0xFFFF6030), null, up, 2.5, 2.5);
    }

    private static void DrawEffect(DrawingContext dc, AVAWolfCastle.Engine.Effect e)
    {
        var p = P(e.Pos);
        double t = e.T;
        switch (e.Kind)
        {
            case EffectKind.Flash:
                var d = Vec.FromAngle(e.Angle);
                var s = new Vec(-d.Y, d.X);
                dc.DrawGeometry(Brush(Alpha(0xFFFFE070, 1 - t)), null, Poly(p + new Point(s.X * 4, s.Y * 4), p + new Point(d.X * 14, d.Y * 14), p - new Point(s.X * 4, s.Y * 4)));
                break;
            case EffectKind.Puff:
                dc.DrawEllipse(Brush(Alpha(0xFFB0A898, 0.7 * (1 - t))), null, p, 3 + 6 * t, 3 + 6 * t);
                break;
            case EffectKind.Spark:
                for (int i = 0; i < 4; i++)
                {
                    var a = Vec.FromAngle(i * 1.6 + e.Pos.X);
                    dc.DrawLine(Pen(Alpha(0xFFFFD070, 1 - t), 1.5), p, p + new Point(a.X * 10 * t + a.X * 2, a.Y * 10 * t + a.Y * 2));
                }
                break;
            case EffectKind.Blast:
                double r = e.Size * Tile * (0.4 + 0.8 * t);
                dc.DrawEllipse(Brush(Alpha(0xFFFF8A2A, 0.8 * (1 - t))), null, p, r, r);
                dc.DrawEllipse(Brush(Alpha(0xFFFFF0B0, 1 - t)), null, p, r * 0.5, r * 0.5);
                break;
            case EffectKind.Dust:
                dc.DrawEllipse(Brush(Alpha(0xFF8A8078, 0.6 * (1 - t))), null, p, 8 + 12 * t, 8 + 12 * t);
                break;
            case EffectKind.Popup:
                // Kept inside the room, however near the wall it happened.
                double half = e.Text.Length * 5.5;
                var at = new Point(Math.Clamp(p.X, FieldX + half + 4, FieldX + Field.Columns * Tile - half - 4), p.Y - 22 * t - 14);
                Text(dc, e.Text, at, 22, Brush(Alpha(e.Color, 1 - t * t)), center: true);
                break;
        }
    }

    // ----- helpers -------------------------------------------------------------------------------

    private static StreamGeometry Poly(params Point[] pts)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(pts[0], true);
            for (int i = 1; i < pts.Length; i++) ctx.LineTo(pts[i]);
            ctx.EndFigure(true);
        }
        return geo;
    }

    private static void Text(DrawingContext dc, string text, Point at, double size, IBrush brush, bool center = false, bool right = false)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Retro, size, brush);
        double x = center ? at.X - ft.Width / 2 : right ? at.X - ft.Width : at.X;
        dc.DrawText(ft, new Point(x, at.Y - ft.Height / 2));
    }
}
