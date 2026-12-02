using Avalonia;
using Avalonia.Media;
using AVAWolfCastle.Engine;
using AVAWolfCastle.Models;

namespace AVAWolfCastle.Views;

public sealed partial class GameCanvas
{
    private const double FooterY = FieldY + Field.Rows * Tile + 4;
    public static readonly Rect MapRect = new(820, 6, 172, 50);

    // ----- the bar along the top ---------------------------------------------------------------

    private void DrawHud(DrawingContext dc)
    {
        var g = Engine;
        dc.FillRectangle(Panel, new Rect(0, 0, ScreenWidth, FieldY - 4));
        Text(dc, "RANK", new Point(FieldX, 16), 22, Dim);
        Text(dc, g.Rank.Name, new Point(FieldX, 40), 32, Gold);
        Text(dc, "SCORE", new Point(230, 16), 22, Dim);
        Text(dc, g.Score.ToString(), new Point(230, 40), 32, White);
        Text(dc, "LIVES", new Point(345, 16), 22, Dim);
        for (int i = 0; i < GameEngine.StartingLives; i++)
            dc.DrawEllipse(Brush(i < g.Lives ? AgentCoat : 0xFF2A2A34), null, new Point(353 + i * 18, 42), 6.5, 6.5);
        Text(dc, "HEALTH", new Point(418, 16), 22, Dim);
        for (int i = 0; i < GameEngine.MaxHealth; i++)
            dc.FillRectangle(Brush(i < g.Health ? (g.Health == 1 ? 0xFFFF4A4A : 0xFF6CF07A) : 0xFF2A2A34), new Rect(420 + i * 16, 35, 12, 14));
        for (int i = 0; i < g.Armor; i++)
            dc.FillRectangle(Brush(0xFF5CB8FF), new Rect(420 + (GameEngine.MaxHealth + i) * 16, 35, 12, 14));
        Text(dc, "BULLETS", new Point(530, 16), 22, Dim);
        Text(dc, g.Bullets.ToString(), new Point(530, 40), 32, g.Bullets == 0 ? Red : White);
        Text(dc, "GRENADES", new Point(610, 16), 22, Dim);
        Text(dc, g.Grenades.ToString(), new Point(610, 40), 32, White);
        // Carried: the uniform (worn or not) and the plans.
        if (g.HasUniform)
        {
            dc.DrawEllipse(Brush(SentryCoat), Pen(g.Disguised ? 0xFF5CB8FF : 0xFF101010, 2), new Point(712, 32), 10, 10);
            dc.DrawEllipse(Brush(SentryHelm), null, new Point(712, 32), 6, 6);
            Text(dc, g.Disguised ? "WORN" : "U", new Point(712, 54), 15, g.Disguised ? Cyan : Dim, center: true);
        }
        if (g.HasPlans)
        {
            dc.FillRectangle(Brush(0xFFF0E8C8), new Rect(744, 22, 28, 20));
            dc.DrawLine(Pen(0xFF8A2020, 1.5), new Point(748, 28), new Point(768, 28));
            dc.DrawLine(Pen(0xFF5A5040, 1), new Point(748, 33), new Point(764, 33));
            dc.DrawLine(Pen(0xFF5A5040, 1), new Point(748, 37), new Point(766, 37));
            Text(dc, "PLANS", new Point(758, 54), 15, Gold, center: true);
        }
        DrawMap(dc);
    }

    /// <summary>The castle's rooms: those seen, the one you're in, and the gate.</summary>
    private void DrawMap(DrawingContext dc)
    {
        var g = Engine;
        var c = g.Castle;
        double w = Math.Min(MapRect.Width / c.Width, 28), h = Math.Min(MapRect.Height / c.Height, 12);
        double x0 = MapRect.Right - w * c.Width, y0 = MapRect.Y + (MapRect.Height - h * c.Height) / 2;
        foreach (var r in c.All())
        {
            var rr = new Rect(x0 + r.X * w + 1, y0 + r.Y * h + 1, w - 2, h - 2);
            bool here = r == g.Room;
            uint col = here ? (_clock % 0.6 < 0.4 ? 0xFFFFD84A : 0xFF8A7A30) : r.Visited ? 0xFF4A5468 : 0xFF1E2028;
            dc.FillRectangle(Brush(col), rr);
            if (r.Visited)
                foreach (var s in r.Doors.Where(s => s is Side.East or Side.South))
                {
                    var link = s == Side.East ? new Rect(rr.Right - 1, rr.Center.Y - 1.5, 4, 3) : new Rect(rr.Center.X - 1.5, rr.Bottom - 1, 3, 4);
                    dc.FillRectangle(Brush(0xFF8A93A6), link);
                }
            if (r.Gate) dc.FillRectangle(Brush(0xFF6CF07A), new Rect(rr.Center.X - 3, rr.Bottom, 6, 2));
        }
    }

    // ----- the bar along the bottom ----------------------------------------------------------------

    private void DrawFooter(DrawingContext dc)
    {
        var g = Engine;
        var bar = new Rect(0, FooterY, ScreenWidth, ScreenHeight - FooterY);
        dc.FillRectangle(Panel, bar);
        double y = bar.Center.Y;
        Text(dc, g.Room.Name, new Point(FieldX, y), 26, Cyan);
        string message = g.Message;
        var target = g.Searching is null ? g.SearchTarget() : null;
        if (target is not null && g.InGame)
            message = target is Chest ch ? (ch.Broken ? "E: EMPTY THE BROKEN CHEST" : "E: PICK THE CHEST'S LOCK") : "E: SEARCH HIM";
        else if (g.MessageTime > 6 && g.InGame)
            message = g.HasPlans ? "TAKE THE PLANS OUT THROUGH THE GATE" : "";
        Text(dc, message, new Point(250, y), 24, target is not null ? Gold : White);
        if (g.Alarms > 0)
            Text(dc, $"ALARMS {g.Alarms}", new Point(FieldX + Field.Columns * Tile, y), 24, g.Alarms >= GameEngine.AlarmsPerHunter ? Red : Brush(0xFFFF9A30), right: true);
    }

    private void DrawBanner(DrawingContext dc)
    {
        var g = Engine;
        if (g.State == GameState.EnterInitials) return;
        bool sticky = g.State is GameState.GameOver or GameState.Escaped;
        if (string.IsNullOrEmpty(g.Banner) || (!sticky && g.BannerTime > 2.6)) return;
        double fade = sticky ? 1 : Math.Clamp((2.6 - g.BannerTime) / 0.5, 0, 1);
        // Away from the player: the upper part of the room, or the lower if the player is up there.
        double my = P(g.Pos).Y < FieldY + 260 ? FieldY + 470 : FieldY + 150;
        var mid = new Point(FieldRect.Center.X, my);
        dc.FillRectangle(Brush(Alpha(0xFF000000, 0.6 * fade)), new Rect(FieldX, mid.Y - 40, FieldRect.Width, string.IsNullOrEmpty(g.Banner2) ? 70 : 100));
        uint col = g.State == GameState.GameOver && !g.Won || g.Banner.StartsWith("YOU ARE HIT") ? 0xFFFF4A4A : g.State == GameState.Escaped || g.Won ? 0xFFFFD84A : 0xFFF2F2F2;
        Text(dc, g.Banner, mid, 64, Brush(Alpha(col, fade)), center: true);
        if (!string.IsNullOrEmpty(g.Banner2))
            Text(dc, g.Banner2, new Point(mid.X, mid.Y + 42), 30, Brush(Alpha(0xFFFFD84A, fade)), center: true);
        if (g.State == GameState.GameOver)
            Text(dc, $"SCORE {g.Score}   CASTLES {g.Castles}   SURRENDERS {g.GuardsYielded}   CHESTS {g.ChestsOpened}", new Point(mid.X, mid.Y + 80), 26, White, center: true);
    }

    private static void Overlay(DrawingContext dc, string big, string small)
    {
        dc.FillRectangle(Brush(0xAA000000), FieldRect);
        Text(dc, big, new Point(FieldRect.Center.X, FieldRect.Center.Y - 20), 72, White, center: true);
        Text(dc, small, new Point(FieldRect.Center.X, FieldRect.Center.Y + 34), 28, Dim, center: true);
    }

    private void DrawAttractCaption(DrawingContext dc)
    {
        var r = new Rect(FieldX, FieldRect.Bottom - 50, FieldRect.Width, 44);
        dc.FillRectangle(Brush(0xAA000000), r);
        if (_clock % 1 < 0.65)
            Text(dc, "DEMONSTRATION  -  PRESS ENTER OR CLICK TO PLAY", r.Center, 30, Gold, center: true);
    }

    // ----- title, tables and initials --------------------------------------------------------------

    private void DrawTitle(DrawingContext dc)
    {
        var g = Engine;
        dc.FillRectangle(Brush(0xD8070609), new Rect(0, 0, ScreenWidth, ScreenHeight));
        double cx = ScreenWidth / 2;
        Text(dc, "AVA", new Point(cx, 58), 56, Dim, center: true);
        Text(dc, "WOLF CASTLE", new Point(cx, 122), 112, Brush(0xFFD84A3A), center: true);
        Text(dc, "STEAL THE WAR PLANS.  GET OUT ALIVE.", new Point(cx, 190), 32, White, center: true);

        string[] steps =
        [
            "SNEAK", "KEEP OUT OF THE GUARDS' SIGHT",
            "LEVEL YOUR GUN", "AND A SENTRY GIVES UP",
            "SEARCH", "CHESTS AND THE FALLEN",
            "ESCAPE", "BY THE GATE, WITH THE PLANS",
        ];
        for (int i = 0; i < 4; i++)
        {
            double x = cx - 345 + i * 230;
            DrawTitleIcon(dc, i, new Point(x, 262));
            Text(dc, steps[i * 2], new Point(x, 310), 28, Gold, center: true);
            Text(dc, steps[i * 2 + 1], new Point(x, 334), 19, Dim, center: true);
        }
        Text(dc, "A UNIFORM FOOLS THE SENTRIES, BUT NOT THE IRON GUARD.", new Point(cx, 392), 24, White, center: true);
        Text(dc, "EVERY THIRD ALARM SENDS ONE HUNTING YOU FROM ROOM TO ROOM.", new Point(cx, 418), 24, Brush(0xFFFF6A4A), center: true);
        Text(dc, "EIGHT RANKS: " + string.Join("  ", Rank.All.Select(r => r.Name)), new Point(cx, 470), 20, Dim, center: true);

        if (_clock % 1 < 0.65)
            Text(dc, "PRESS ENTER OR CLICK TO START", new Point(cx, 560), 40, White, center: true);
        Text(dc, "MOVE: WASD OR ARROWS   AIM: MOUSE   FIRE: CLICK OR SPACE   GRENADE: RIGHT-CLICK OR G", new Point(cx, 620), 22, Dim, center: true);
        Text(dc, "SEARCH: E   UNIFORM: U   RUN: SHIFT   PAUSE: P   GAMEPAD TOO", new Point(cx, 646), 22, Dim, center: true);
        Text(dc, $"HIGH SCORE {g.HighScores.TopScore}", new Point(cx, 700), 26, Cyan, center: true);
        Text(dc, "© 2026 LONNIE WATSON", new Point(cx, 740), 20, Dim, center: true);
    }

    private void DrawTitleIcon(DrawingContext dc, int i, Point at)
    {
        switch (i)
        {
            case 0:
                // A sentry's cone, and the agent just outside it.
                dc.DrawGeometry(Brush(0x33FFF0A0), null, Poly(at + new Point(-30, 0), at + new Point(30, -22), at + new Point(30, 22)));
                dc.DrawEllipse(Brush(SentryCoat), Pen(0xFF101010, 1.5), at + new Point(-30, 0), 10, 10);
                dc.DrawEllipse(Brush(SentryHelm), null, at + new Point(-29, 0), 6, 6);
                dc.DrawEllipse(Brush(AgentCoat), Pen(0xFF101010, 1.5), at + new Point(36, 26), 10, 10);
                break;
            case 1:
                dc.DrawEllipse(Brush(SentryCoat), Pen(0xFF101010, 1.5), at + new Point(18, 0), 11, 11);
                dc.DrawEllipse(Brush(AgentHead), null, at + new Point(18 - 11, -7), 3.5, 3.5);
                dc.DrawEllipse(Brush(AgentHead), null, at + new Point(18 + 11, -7), 3.5, 3.5);
                dc.DrawEllipse(Brush(SentryHelm), null, at + new Point(18, 0), 6.5, 6.5);
                dc.DrawEllipse(Brush(AgentCoat), Pen(0xFF101010, 1.5), at + new Point(-24, 0), 11, 11);
                dc.DrawLine(Pen(0xFF101014, 4), at + new Point(-16, 3), at + new Point(-2, 3));
                dc.DrawLine(Pen(0x99FFD84A, 1), at + new Point(-2, 3), at + new Point(8, 2));
                break;
            case 2:
                var r = new Rect(at.X - 16, at.Y - 10, 32, 22);
                dc.FillRectangle(Brush(0xFF3A2410), r);
                dc.FillRectangle(Brush(0xFF8A5A30), r.Deflate(2));
                dc.FillRectangle(Brush(0xFF5A5A62), new Rect(r.X + 5, r.Y, 3, r.Height));
                dc.FillRectangle(Brush(0xFF5A5A62), new Rect(r.Right - 8, r.Y, 3, r.Height));
                dc.FillRectangle(Brush(0xFFE0B040), new Rect(r.Center.X - 3, r.Y + 6, 6, 7));
                break;
            default:
                dc.FillRectangle(Brush(0xFF4A7A3A), new Rect(at.X - 20, at.Y - 14, 40, 28));
                for (int k = 0; k < 5; k++) dc.FillRectangle(Brush(0xFF2A2420), new Rect(at.X - 18 + k * 8, at.Y - 14, 2, 10));
                dc.FillRectangle(Brush(0xFFF0E8C8), new Rect(at.X - 8, at.Y + 2, 16, 11));
                break;
        }
    }

    private void DrawHighScores(DrawingContext dc)
    {
        dc.FillRectangle(Brush(0xC0000000), new Rect(0, 0, ScreenWidth, ScreenHeight));
        double cx = ScreenWidth / 2;
        Text(dc, "THE AGENTS' ROLL OF HONOUR", new Point(cx, 100), 56, Gold, center: true);
        Text(dc, "PLACE", new Point(260, 170), 30, Dim);
        Text(dc, "SCORE", new Point(530, 170), 30, Dim, right: true);
        Text(dc, "NAME", new Point(590, 170), 30, Dim);
        Text(dc, "RANK", new Point(690, 170), 30, Dim);
        var table = Engine.HighScores.Entries;
        for (int i = 0; i < table.Count; i++)
        {
            var e = table[i];
            bool fresh = i == Engine.NewEntryIndex;
            if (fresh && _clock % 0.5 > 0.35) continue;
            var brush = fresh ? Gold : i == 0 ? Cyan : White;
            string place = i switch { 0 => "1ST", 1 => "2ND", 2 => "3RD", _ => $"{i + 1}TH" };
            string rank = Rank.All[Math.Clamp(e.Rank - 1, 0, Rank.All.Count - 1)].Name;
            double y = 210 + i * 40;
            Text(dc, place, new Point(260, y), 38, brush);
            Text(dc, e.Score.ToString(), new Point(530, y), 38, brush, right: true);
            Text(dc, e.Initials, new Point(590, y), 38, brush);
            Text(dc, rank, new Point(690, y), 38, brush);
        }
        if (_clock % 1 < 0.65)
            Text(dc, "PRESS ENTER OR CLICK TO PLAY", new Point(cx, 680), 36, White, center: true);
    }

    private void DrawInitials(DrawingContext dc)
    {
        var entry = Engine.Initials;
        if (entry is null) return;
        var box = new Rect(FieldRect.Center.X - 300, FieldY + 300, 600, 220);
        dc.FillRectangle(Brush(0xEE10141E), box);
        dc.DrawRectangle(null, Pen(0xFFFFD84A, 2), box);
        Text(dc, "A NEW HIGH SCORE!", new Point(box.Center.X, box.Y + 34), 44, Gold, center: true);
        Text(dc, $"SCORE {Engine.Score}   {Engine.Rank.Name}", new Point(box.Center.X, box.Y + 74), 30, White, center: true);
        for (int i = 0; i < HighScoreTable.InitialsLength; i++)
        {
            var at = new Point(box.Center.X - 60 + i * 60, box.Y + 130);
            bool cursor = i == entry.Cursor;
            Text(dc, entry.Initials[i].ToString(), at, 72, cursor ? Gold : White, center: true);
            if (cursor && _clock % 0.6 < 0.4)
                dc.FillRectangle(Gold, new Rect(at.X - 18, at.Y + 32, 36, 4));
        }
        Text(dc, "TYPE, OR UP/DOWN AND SPACE.  ENTER WHEN DONE", new Point(box.Center.X, box.Bottom - 22), 22, Dim, center: true);
    }
}
