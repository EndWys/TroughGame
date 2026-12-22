// FEAT-013 frame generator (DEC-005), not production code: it is not compiled into the project.
// Run one entry from the project root in the connected Editor, for example:
//   unity command script run --file <this file> --entry PlayerSword --project-path D:/Repositories/TroughGame --timeout 600
// Player entries: PlayerSword, PlayerSpin, PlayerIce, PlayerHit, PlayerDeath (all four directions each).
// Enemy entries: EnemyIdle (cc9495a sprites cut out of the white background, scaled 1024/1254), EnemyAttack (front limbs
// stretched forward by a smooth limb warp, claw trail), EnemyDash (whole-sprite squash and stretch, speed lines), EnemyHit,
// EnemyDeath (alpha on frames 3 and 4), EnemyLimbDebug (limb weight overlay). Integration entries: Clips, Controllers,
// Config, Prefab (player) and EnemyClips, EnemyController, EnemyConfig, EnemyPrefabs (enemy).
// Frames are cut out of the Idle sprite of the same direction (forearm and sword polygons traced by hand on the
// 1024 source), rotated and shifted, the hole is refilled, trails and the ice spear are drawn by code. Work is done
// in 1024 and written at OutputSize (512, PPU 50, the same size in the world as Idle 1024 at PPU 100).
// Point coordinates are source pixels with the origin at the top left, positive angles are clockwise on screen.
// Directions are ordered SouthEast, SouthWest, NorthWest, NorthEast (clockwise on screen); the spin follows it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectCore.GameCore;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class GenerateCombatFrames
{
    private const string Root = "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Player/Assets/";
    private const string FramesRoot = Root + "Animations/Frames/";
    private const string EvidenceDir = ".ai/evidence/tg-22-combat-system/FEAT-013/";
    private const int Size = 1024;
    private const int TrailSize = 512;
    private const int OutputSize = 512;      // 1024 regenerates the frames at the source resolution (PPU 100)
    private const float HipY = 700f;         // nothing below the hips moves in arm poses, so the feet stay as in Idle
    // The entity root in frame pixels: Trail is a child of Visual (scale 0.15, centre (0; 0.4)) placed at the root.
    private static readonly Vector2 RootPoint = new Vector2(512f, 778.7f);

    private static readonly string[] DirNames = { "SouthEast", "SouthWest", "NorthWest", "NorthEast" };
    private static readonly float[] DirAngle = { 45f, 135f, 225f, 315f };
    private static readonly float[] SpinBlade = { 20f, 160f, 200f, 340f };
    private static readonly float[] BladeIdle = { 65f, 112f, 0f, 62f };

    private struct Pose
    {
        public float Angle;   // forearm rotation, degrees
        public Vector2 Shift; // elbow shift
        public float Lean;    // horizontal shear of the torso at shoulder height
        public float Blade;   // donor sword only: blade direction on screen
        public bool Behind;   // donor sword only: arm and sword behind the body
    }

    private class Rig
    {
        public int D;
        public Color[] Idle, Body, Arm, Forearm;
        public Vector2[] ArmPoly, ForearmPoly, CapePoly;
        public Vector2 Elbow, HandFromElbow;
        public int ThinFill, FillOffset, FootFrom, FootTo;
        public Func<int, int, bool> Discard = (x, y) => false;
        public Color[] Sword;
        public Vector2 SwordGrip;
        public float SwordAngle;
        public int Lowest;
        public float FootX;
        public float ForearmIdle { get { return Mathf.Atan2(HandFromElbow.y, HandFromElbow.x) * Mathf.Rad2Deg; } }
    }

    private class ActionResult
    {
        public string Action, TrailName;
        public List<Color[]> Frames = new List<Color[]>();
        public List<Color[]> Trails = new List<Color[]>();
        public List<int> TrailIndex = new List<int>();
        public List<bool> Active = new List<bool>();
        public char Shape;        // 'S' sword box, 'C' spin circle, 'I' ice line, ' ' none
        public float TrailPpu;
        public bool TrailInFront;
    }

    private static readonly Dictionary<int, Rig> Rigs = new Dictionary<int, Rig>();

    private static Vector2 V(float x, float y) { return new Vector2(x, y); }

    private static Vector2[] Zoom(float ox, float oy, float zoom, params float[] xy)
    {
        var points = new Vector2[xy.Length / 2];
        for (int i = 0; i < points.Length; i++) points[i] = V(ox + xy[i * 2] / zoom, oy + xy[i * 2 + 1] / zoom);
        return points;
    }

    // ---------------------------------------------------------------- rigs

    private static Rig GetRig(int d)
    {
        Rig cached;
        if (Rigs.TryGetValue(d, out cached)) return cached;
        var r = new Rig { D = d };
        string name = DirNames[d];
        r.Idle = LoadPixels(FramesRoot + "Idle" + name + "/Sprite_Player_Idle_" + name + "_000.png");
        switch (d)
        {
            case 0: // SouthEast, traced on a 2x zoom of the crop that starts at (340, 300)
                r.ArmPoly = Zoom(340, 300, 2,
                    106, 350, 192, 345, 202, 440, 197, 540, 212, 578, 245, 562, 266, 574, 244, 604, 224, 618, 262, 690, 380, 965, 452, 1232,
                    436, 1232, 385, 1155, 280, 940, 182, 655, 160, 690, 136, 688, 166, 625, 146, 598, 112, 562, 108, 505, 76, 500, 74, 468,
                    112, 466, 114, 420, 100, 380);
                r.ForearmPoly = Zoom(340, 300, 2,
                    106, 350, 192, 345, 202, 440, 197, 540, 212, 578, 245, 562, 266, 574, 244, 604, 224, 618, 166, 625, 146, 598, 112, 562,
                    108, 505, 76, 500, 74, 468, 112, 466, 114, 420, 100, 380);
                r.CapePoly = Zoom(340, 300, 2, 112, 340, 230, 340, 300, 700, 250, 840, 120, 850, 45, 840, 75, 660, 105, 540);
                r.Elbow = V(412, 468); r.HandFromElbow = V(45, 122);
                r.ThinFill = 40; r.FillOffset = 52; r.FootFrom = 430; r.FootTo = 490;
                break;
            case 1: // SouthWest, traced on a 2x zoom of the crop that starts at (200, 300)
                r.ArmPoly = Zoom(200, 300, 2,
                    365, 285, 470, 300, 465, 320, 448, 380, 440, 410, 432, 440, 425, 470, 420, 500, 405, 525, 405, 560, 402, 600, 410, 622, 400, 628,
                    358, 640, 277, 830, 203, 990, 140, 1105, 70, 1170, 78, 1105, 108, 990, 177, 830, 262, 640, 262, 590, 262, 545, 268, 520,
                    325, 510, 330, 470, 340, 405);
                r.ForearmPoly = Zoom(200, 300, 2,
                    365, 285, 470, 300, 465, 320, 448, 380, 440, 410, 432, 440, 425, 470, 420, 500, 405, 525, 395, 555, 350, 570, 300, 555,
                    265, 545, 268, 520, 325, 510, 330, 470, 340, 405);
                r.CapePoly = Zoom(200, 300, 2, 410, 300, 480, 300, 470, 330, 452, 380, 440, 420, 425, 470, 410, 480);
                r.Elbow = V(407, 450); r.HandFromElbow = V(-32, 110);
                r.ThinFill = 40; r.FillOffset = 50; r.FootFrom = 540; r.FootTo = 600;
                break;
            case 2: // NorthWest: only the hilt is visible, the forearm is its own and the blade comes from NorthEast (DEC-004, temporary)
                r.ArmPoly = new[]
                {
                    V(577, 432), V(622, 432), V(617, 467), V(611, 500), V(617, 510), V(638, 506), V(649, 519), V(640, 529),
                    V(617, 530), V(612, 542), V(599, 546), V(597, 561), V(586, 561), V(580, 542), V(573, 522), V(576, 505),
                    V(587, 499), V(582, 465)
                };
                r.ForearmPoly = r.ArmPoly;
                r.CapePoly = new[] { V(572, 505), V(592, 498), V(600, 540), V(592, 568), V(578, 540) };
                r.FillOffset = -22; r.ThinFill = 0;
                r.Discard = (x, y) => x > 613 && y > 502 && y < 533; // the visible pommel of the hidden sword
                r.Elbow = V(598, 436); r.HandFromElbow = V(-1, 87);
                r.FootFrom = 530; r.FootTo = 580;
                Color[] donor = GetRig(3).Idle;
                var outline = new[]
                {
                    V(678, 551), V(693, 554), V(690, 567), V(673, 591), V(685, 603), V(794, 808), V(795, 819), V(785, 819),
                    V(768, 800), V(653, 615), V(645, 641), V(634, 641), V(635, 628), V(655, 598), V(663, 577)
                };
                r.Sword = new Color[Size * Size];
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    if (Inside(outline, V(x + 0.5f, y + 0.5f))) r.Sword[y * Size + x] = donor[y * Size + x];
                r.SwordGrip = V(652, 582); r.SwordAngle = 60f;
                break;
            default: // NorthEast, traced on a 2x zoom of the crop that starts at (450, 350)
                r.ArmPoly = Zoom(450, 350, 2,
                    300, 295, 350, 265, 385, 300, 405, 350, 420, 385, 425, 405, 460, 408, 480, 418, 472, 440, 452, 447, 458, 490, 467, 520,
                    640, 800, 668, 880, 684, 950, 618, 880, 551, 800, 456, 620, 420, 560, 398, 585, 378, 582, 372, 565, 395, 530, 380, 495,
                    365, 490, 345, 470, 330, 440, 325, 400, 335, 380, 335, 330, 310, 320);
                r.ForearmPoly = Zoom(450, 350, 2,
                    300, 295, 350, 265, 385, 300, 405, 350, 420, 385, 425, 405, 425, 440, 415, 470, 390, 480, 365, 490, 345, 470, 330, 440,
                    325, 400, 335, 380, 335, 330, 310, 320);
                r.CapePoly = Zoom(450, 350, 2, 300, 300, 352, 300, 350, 470, 330, 470, 310, 420);
                r.Elbow = V(620, 495); r.HandFromElbow = V(22, 75);
                r.ThinFill = 40; r.FillOffset = -50; r.FootFrom = 560; r.FootTo = 660;
                break;
        }
        BuildRig(r);
        Rigs[d] = r;
        return r;
    }

    private static void BuildRig(Rig r)
    {
        var armMask = new bool[Size * Size];
        var foreMask = new bool[Size * Size];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            Vector2 p = V(x + 0.5f, y + 0.5f);
            armMask[y * Size + x] = Inside(r.ArmPoly, p);
            foreMask[y * Size + x] = Inside(r.ForearmPoly, p);
        }
        r.Arm = new Color[Size * Size];
        r.Forearm = new Color[Size * Size];
        r.Body = new Color[Size * Size];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            int i = y * Size + x;
            if (armMask[i] && !r.Discard(x, y)) r.Arm[i] = r.Idle[i];
            if (foreMask[i] && !r.Discard(x, y)) r.Forearm[i] = r.Idle[i];
            r.Body[i] = armMask[i] ? Fill(r, armMask, x, y) : r.Idle[i];
        }
        if (r.D == 2) r.Arm = r.Forearm;
        // Lowest opaque row of the standing foot and its centre, the sword and the arm excluded.
        r.Lowest = LowestRow(r.Idle, r, out r.FootX);
    }

    // Rebuilds the body behind the removed arm from one row: a blend between both sides where the silhouette
    // continues, a shifted copy of the texture inside CapePoly, otherwise transparent.
    private static Color Fill(Rig r, bool[] mask, int x, int y)
    {
        Color[] source = r.Idle;
        int left = x, right = x;
        while (left > 0 && mask[y * Size + left]) left--;
        while (right < Size - 1 && mask[y * Size + right]) right++;
        Color a = source[y * Size + left];
        Color b = source[y * Size + right];
        bool cape = Inside(r.CapePoly, V(x + 0.5f, y + 0.5f));
        if (!cape)
        {
            if (source[y * Size + x].a < 0.5f) return Color.clear;
            bool thin = right - left <= r.ThinFill && a.a >= 0.5f && b.a >= 0.5f;
            return thin ? Color.Lerp(a, b, (x - left) / (float)Mathf.Max(1, right - left)) : Color.clear;
        }
        int sampleX = Mathf.Clamp(x + r.FillOffset, 0, Size - 1);
        Color c = mask[y * Size + sampleX] ? (r.FillOffset > 0 ? b : a) : source[y * Size + sampleX];
        if (c.a >= 0.5f) return c;
        return r.FillOffset > 0 ? b : a;
    }

    // ---------------------------------------------------------------- pixels

    private static Color[] LoadPixels(string path)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.LoadImage(File.ReadAllBytes(path));
        Color[] source = texture.GetPixels();
        var result = new Color[source.Length];
        for (int y = 0; y < texture.height; y++)
            Array.Copy(source, (texture.height - 1 - y) * texture.width, result, y * texture.width, texture.width);
        UnityEngine.Object.DestroyImmediate(texture);
        return result;
    }

    private static void SavePng(string path, Color[] topDown, int width, int height)
    {
        var flipped = new Color[topDown.Length];
        for (int y = 0; y < height; y++) Array.Copy(topDown, y * width, flipped, (height - 1 - y) * width, width);
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.SetPixels(flipped);
        File.WriteAllBytes(path, texture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(texture);
    }

    private static Color[] Downsample(Color[] source, int size, int target)
    {
        if (size == target) return source;
        int k = size / target;
        var result = new Color[target * target];
        for (int y = 0; y < target; y++)
        for (int x = 0; x < target; x++)
        {
            Vector4 sum = Vector4.zero;
            for (int dy = 0; dy < k; dy++)
            for (int dx = 0; dx < k; dx++)
            {
                Color c = source[(y * k + dy) * size + x * k + dx];
                sum += new Vector4(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
            }
            float n = k * k;
            result[y * target + x] = sum.w <= 0.0001f ? Color.clear : new Color(sum.x / sum.w, sum.y / sum.w, sum.z / sum.w, sum.w / n);
        }
        return result;
    }

    private static bool Inside(Vector2[] polygon, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            Vector2 a = polygon[i], b = polygon[j];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
        }
        return inside;
    }

    private static Color Sample(Color[] source, float x, float y)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float tx = x - x0, ty = y - y0;
        Vector4 sum = Vector4.zero;
        for (int dy = 0; dy < 2; dy++)
        for (int dx = 0; dx < 2; dx++)
        {
            int sx = x0 + dx, sy = y0 + dy;
            if (sx < 0 || sy < 0 || sx >= Size || sy >= Size) continue;
            Color c = source[sy * Size + sx];
            float w = (dx == 0 ? 1 - tx : tx) * (dy == 0 ? 1 - ty : ty);
            sum += new Vector4(c.r * c.a, c.g * c.a, c.b * c.a, c.a) * w; // premultiplied, no dark fringe
        }
        return sum.w <= 0.001f ? Color.clear : new Color(sum.x / sum.w, sum.y / sum.w, sum.z / sum.w, sum.w);
    }

    private static Color Over(Color top, Color bottom)
    {
        float a = top.a + bottom.a * (1 - top.a);
        if (a <= 0f) return Color.clear;
        Color c = (top * top.a + bottom * bottom.a * (1 - top.a)) / a;
        c.a = a;
        return c;
    }

    private static float LeanAt(float lean, float y) { return lean * Mathf.Clamp01((HipY - y) / 400f); }

    // ---------------------------------------------------------------- composition

    // forearmOnly: the sword is erased (ice spear). Otherwise the arm carries its own sword, or the donor blade for NorthWest.
    private static Color[] Compose(Rig r, Pose pose, bool forearmOnly)
    {
        Color[] arm = forearmOnly ? r.Forearm : r.Arm;
        Color[] sword = forearmOnly ? null : r.Sword;
        var result = new Color[Size * Size];
        Vector2 pivot = r.Elbow + pose.Shift + V(LeanAt(pose.Lean, r.Elbow.y), 0);
        float rad = pose.Angle * Mathf.Deg2Rad, cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
        Vector2 hand = pivot + (Vector2)(Quaternion.Euler(0, 0, pose.Angle) * r.HandFromElbow);
        float turn = (pose.Blade - r.SwordAngle) * Mathf.Deg2Rad, c = Mathf.Cos(turn), n = Mathf.Sin(turn);
        for (int y = 60; y < 1010; y++)
        for (int x = 40; x < 1010; x++)
        {
            Color under = y >= HipY ? r.Body[y * Size + x] : Sample(r.Body, x - LeanAt(pose.Lean, y), y);
            float ox = x - pivot.x, oy = y - pivot.y;
            Color over = Sample(arm, r.Elbow.x + ox * cos + oy * sin, r.Elbow.y - ox * sin + oy * cos);
            if (sword == null)
            {
                result[y * Size + x] = Over(over, under);
                continue;
            }
            float hx = x - hand.x, hy = y - hand.y;
            Color blade = Sample(sword, r.SwordGrip.x + hx * c + hy * n, r.SwordGrip.y - hx * n + hy * c);
            result[y * Size + x] = pose.Behind ? Over(under, Over(over, blade)) : Over(over, Over(blade, under));
        }
        return result;
    }

    private static Color[] Translate(Color[] source, int dx, int dy)
    {
        var result = new Color[source.Length];
        for (int y = 0; y < Size; y++)
        {
            int sy = y - dy;
            if (sy < 0 || sy >= Size) continue;
            for (int x = 0; x < Size; x++)
            {
                int sx = x - dx;
                if (sx >= 0 && sx < Size) result[y * Size + x] = source[sy * Size + sx];
            }
        }
        return result;
    }

    // Whole-sprite rotation around a point (the feet), a shift, darkening and opacity. Positive angle is clockwise.
    private static Color[] Warp(Color[] source, Vector2 pivot, float angle, Vector2 shift, float dark, float alpha)
    {
        var result = new Color[Size * Size];
        float rad = angle * Mathf.Deg2Rad, cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            float ox = x - shift.x - pivot.x, oy = y - shift.y - pivot.y;
            Color c = Sample(source, pivot.x + ox * cos + oy * sin, pivot.y - ox * sin + oy * cos);
            if (c.a <= 0f) continue;
            result[y * Size + x] = new Color(c.r * dark, c.g * dark, c.b * dark, c.a * alpha);
        }
        return result;
    }

    // ---------------------------------------------------------------- feet

    // Lowest opaque row of the standing foot in the foot columns, outside the idle arm polygon. footX is the foot centre.
    private static int LowestRow(Color[] pixels, Rig r, out float footX)
    {
        footX = (r.FootFrom + r.FootTo) / 2f;
        for (int y = Size - 1; y >= 0; y--)
        for (int x = r.FootFrom; x < r.FootTo; x++)
            if (pixels[y * Size + x].a > 0.5f && !Inside(r.ArmPoly, V(x + 0.5f, y + 0.5f)))
            {
                float sum = 0, count = 0;
                for (int yy = y; yy > y - 25; yy--)
                for (int xx = r.FootFrom; xx < r.FootTo; xx++)
                    if (pixels[yy * Size + xx].a > 0.5f && !Inside(r.ArmPoly, V(xx + 0.5f, yy + 0.5f))) { sum += xx; count++; }
                footX = sum / Mathf.Max(1, count);
                return y;
            }
        return -1;
    }

    private static int LowestRow(Color[] pixels, Rig r)
    {
        float unused;
        return LowestRow(pixels, r, out unused);
    }

    private static int LowestOpaque(Color[] pixels)
    {
        for (int y = Size - 1; y >= 0; y--)
        for (int x = 0; x < Size; x++)
            if (pixels[y * Size + x].a > 0.5f) return y;
        return -1;
    }

    private static int LostPixels(Rig r, Color[] frame)
    {
        int lost = 0;
        for (int y = (int)HipY; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            int i = y * Size + x;
            if (r.Idle[i].a <= 0.5f || frame[i].a >= 0.5f) continue;
            if (Inside(r.ArmPoly, V(x + 0.5f, y + 0.5f))) continue;
            lost++;
        }
        return lost;
    }

    // ---------------------------------------------------------------- poses

    private static Pose Mirror(Pose p)
    {
        return new Pose { Angle = -p.Angle, Shift = V(-p.Shift.x, p.Shift.y), Lean = -p.Lean, Blade = 180f - p.Blade, Behind = p.Behind };
    }

    private static Pose[] SwordPoses(int d)
    {
        Pose[] se =
        {
            new Pose { Angle = 95, Shift = V(-6, -8), Lean = -6 },
            new Pose { Angle = 165, Shift = V(-10, -22), Lean = -12 },
            new Pose { Angle = -75, Shift = V(10, -4), Lean = 10 },
            new Pose { Angle = -35, Shift = V(14, 6), Lean = 16 },
            new Pose { Angle = -18, Shift = V(8, 4), Lean = 10 },
            new Pose { Angle = -6, Shift = V(2, 0), Lean = 3 }
        };
        switch (d)
        {
            case 0: return se;
            case 1: return se.Select(Mirror).ToArray();
            case 2:
                return new[]
                {
                    new Pose { Angle = -65, Blade = -30, Shift = V(6, -8), Lean = 8 },
                    new Pose { Angle = -135, Blade = -75, Shift = V(8, -20), Lean = 12 },
                    new Pose { Angle = 100, Blade = -115, Shift = V(-70, -120), Lean = -10, Behind = true },
                    new Pose { Angle = 70, Blade = -150, Shift = V(-140, -85), Lean = -16, Behind = true },
                    new Pose { Angle = 35, Blade = 175, Shift = V(-140, -30), Lean = -10, Behind = true },
                    new Pose { Angle = 6, Blade = 140, Shift = V(-2, 0), Lean = -3, Behind = true }
                };
            default: // NorthEast: wind up behind (down-left, left), sweep up and over to the up-right facing
                float[] blades = { 120, 175, -110, -60, -10, 40 };
                Vector2[] shifts = { V(-8, 8), V(-12, 14), V(10, -10), V(14, -14), V(6, -4), V(2, 0) };
                float[] leans = { -6, -12, 10, 16, 10, 3 };
                var poses = new Pose[6];
                for (int i = 0; i < 6; i++) poses[i] = new Pose { Angle = blades[i] - BladeIdle[3], Shift = shifts[i], Lean = leans[i], Blade = blades[i] };
                return poses;
        }
    }

    private static Pose SpinPose(Rig r)
    {
        float target = SpinBlade[r.D];
        float sign = Mathf.Cos(DirAngle[r.D] * Mathf.Deg2Rad) >= 0 ? 1f : -1f;
        if (r.Sword != null) return new Pose { Angle = target - r.ForearmIdle, Blade = target, Behind = true, Shift = V(4 * sign, -6), Lean = 4 * sign };
        return new Pose { Angle = target - BladeIdle[r.D], Shift = V(4 * sign, -6), Lean = 4 * sign };
    }

    // ---------------------------------------------------------------- trails

    private static Color[] CrescentTrail(float from, float to, float strength, bool reversed, float scale)
    {
        var result = new Color[TrailSize * TrailSize];
        for (int y = 0; y < TrailSize; y++)
        for (int x = 0; x < TrailSize; x++)
        {
            float dx = (x + 0.5f - TrailSize / 2f) * scale, dy = (y + 0.5f - TrailSize / 2f) * scale;
            float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            while (angle < from) angle += 360f;
            while (angle >= from + 360f) angle -= 360f;
            if (angle > to) continue;
            float along = (angle - from) / (to - from); // 0 tail, 1 head
            if (reversed) along = 1f - along;
            float thickness = 340f * Mathf.Sin(Mathf.Lerp(0.05f, 0.92f, along) * Mathf.PI * 0.85f);
            float depth = (810f - Mathf.Sqrt(dx * dx + dy * dy)) / Mathf.Max(1f, thickness);
            if (depth < 0f || depth > 1f) continue;
            float alpha = strength * along * (1f - depth) * Mathf.Clamp01(depth * 12f);
            result[y * TrailSize + x] = new Color(0.86f, 0.92f, 1f, Mathf.Clamp01(alpha * 1.3f)); // steel, white edge
        }
        return result;
    }

    // Fire ring of the hitbox radius (0.9 units = 600 source px), swept clockwise from the facing angle.
    private static Color[] RingTrail(float start, float sweep, float strength, float scale)
    {
        var result = new Color[TrailSize * TrailSize];
        for (int y = 0; y < TrailSize; y++)
        for (int x = 0; x < TrailSize; x++)
        {
            float dx = (x + 0.5f - TrailSize / 2f) * scale, dy = (y + 0.5f - TrailSize / 2f) * scale;
            float radius = Mathf.Sqrt(dx * dx + dy * dy);
            float t = (radius - 470f) / 190f;
            if (t < 0f || t > 1f) continue;
            float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            float rel = ((angle - start) % 360f + 360f) % 360f;
            if (rel > sweep) continue;
            float along = rel / sweep;
            float alpha = strength * (0.2f + 0.8f * along) * Mathf.Sin(t * Mathf.PI);
            Color inner = new Color(1f, 0.18f, 0.05f), middle = new Color(1f, 0.55f, 0.1f), outer = new Color(1f, 0.92f, 0.35f);
            Color c = t < 0.5f ? Color.Lerp(inner, middle, t * 2f) : Color.Lerp(middle, outer, (t - 0.5f) * 2f);
            c.a = Mathf.Clamp01(alpha * 1.4f);
            result[y * TrailSize + x] = c;
        }
        return result;
    }

    // Frost strip along the thrust line (0.1 .. 1.7 units) with snowflakes.
    private static Color[] FrostTrail(Vector2 dir, float length01, float strength, float scale)
    {
        var result = new Color[TrailSize * TrailSize];
        float startAt = 67f, endAt = startAt + 1066f * length01;
        for (int y = 0; y < TrailSize; y++)
        for (int x = 0; x < TrailSize; x++)
        {
            Vector2 p = V((x + 0.5f - TrailSize / 2f) * scale, (y + 0.5f - TrailSize / 2f) * scale);
            float along = Vector2.Dot(p, dir), perp = Mathf.Abs(p.x * dir.y - p.y * dir.x);
            if (along < startAt || along > endAt) continue;
            float u = (along - startAt) / 1066f;
            float half = 95f * (1f - 0.65f * u);
            if (perp > half) continue;
            float edge = 1f - perp / half;
            float fade = Mathf.Clamp01((along - startAt) / 60f) * Mathf.Clamp01((endAt - along) / 80f);
            float alpha = strength * (0.25f + 0.55f * edge) * fade;
            Color c = Color.Lerp(new Color(0.45f, 0.78f, 1f), Color.white, Mathf.Pow(1f - edge, 3f));
            c.a = Mathf.Clamp01(alpha);
            result[y * TrailSize + x] = c;
        }
        var random = new System.Random(7);
        for (int f = 0; f < 16; f++)
        {
            float u = (float)random.NextDouble() * length01, side = ((float)random.NextDouble() * 2f - 1f) * 0.9f;
            float along = startAt + 1066f * u, half = 95f * (1f - 0.65f * u);
            Vector2 centre = dir * along + V(-dir.y, dir.x) * (side * half * 1.2f);
            float radius = 3f + (float)random.NextDouble() * 3f;
            int cx = Mathf.RoundToInt(centre.x / scale + TrailSize / 2f), cy = Mathf.RoundToInt(centre.y / scale + TrailSize / 2f);
            for (int arm = 0; arm < 3; arm++)
            {
                float a = arm * Mathf.PI / 3f + f;
                for (float s = -radius; s <= radius; s += 0.5f)
                {
                    int px = cx + Mathf.RoundToInt(Mathf.Cos(a) * s), py = cy + Mathf.RoundToInt(Mathf.Sin(a) * s);
                    if (px < 0 || py < 0 || px >= TrailSize || py >= TrailSize) continue;
                    result[py * TrailSize + px] = new Color(0.9f, 0.97f, 1f, Mathf.Clamp01(strength * 1.1f));
                }
            }
        }
        return result;
    }

    // ---------------------------------------------------------------- ice spear

    private static void DrawSpear(Color[] image, Vector2 hand, Vector2 dir, float length)
    {
        if (length < 20f) return;
        float tip = 110f;
        Vector2 side = V(-dir.y, dir.x);
        int minX = Mathf.Max(0, (int)(Mathf.Min(hand.x, hand.x + dir.x * length) - 40)), maxX = Mathf.Min(Size - 1, (int)(Mathf.Max(hand.x, hand.x + dir.x * length) + 40));
        int minY = Mathf.Max(0, (int)(Mathf.Min(hand.y, hand.y + dir.y * length) - 40)), maxY = Mathf.Min(Size - 1, (int)(Mathf.Max(hand.y, hand.y + dir.y * length) + 40));
        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
        {
            Vector2 p = V(x + 0.5f, y + 0.5f) - hand;
            float along = Vector2.Dot(p, dir), perp = Vector2.Dot(p, side);
            if (along < -20f || along > length) continue;
            Color c;
            float coverage;
            float shaftEnd = length - tip;
            if (along <= shaftEnd)
            {
                float half = 7f;
                if (Mathf.Abs(perp) > half) continue;
                coverage = Mathf.Clamp01((half - Mathf.Abs(perp)) / 1.5f);
                c = Color.Lerp(new Color(0.55f, 0.72f, 0.9f), new Color(0.85f, 0.95f, 1f), (perp + half) / (2f * half));
                if (along < 0f) coverage *= Mathf.Clamp01(1f + along / 20f);
            }
            else
            {
                float u = (along - shaftEnd) / tip;
                float half = 30f * (u < 0.3f ? u / 0.3f : (1f - u) / 0.7f);
                if (Mathf.Abs(perp) > half) continue;
                coverage = Mathf.Clamp01((half - Mathf.Abs(perp)) / 1.5f);
                float facet = perp > 0 ? 0.55f : 0.8f; // two lit facets, a crystal point
                c = Color.Lerp(new Color(0.35f, 0.7f, 1f), Color.white, facet * (1f - Mathf.Abs(perp) / Mathf.Max(1f, half) * 0.5f));
            }
            c.a = coverage;
            image[y * Size + x] = Over(c, image[y * Size + x]);
        }
    }

    // ---------------------------------------------------------------- actions

    public static string PlayerSword()
    {
        var results = new ActionResult[4];
        for (int d = 0; d < 4; d++)
        {
            Rig r = GetRig(d);
            var a = results[d] = new ActionResult { Action = "AttackSword", TrailName = "AttackSwordTrail", Shape = 'S', TrailPpu = 25f, TrailInFront = d < 2 };
            Pose[] poses = SwordPoses(d);
            for (int f = 0; f < 6; f++) { a.Frames.Add(Compose(r, poses[f], false)); a.Active.Add(f == 2 || f == 3); }
            a.TrailIndex.AddRange(new[] { -1, -1, 0, 1, 2, -1 });
            float[][] arcs;
            bool reversed;
            switch (d)
            {
                case 0: arcs = new[] { new[] { -5f, 60f, 1f }, new[] { -5f, 95f, 0.9f }, new[] { 30f, 98f, 0.4f } }; reversed = false; break;
                case 1: arcs = new[] { new[] { 120f, 185f, 1f }, new[] { 85f, 185f, 0.9f }, new[] { 82f, 150f, 0.4f } }; reversed = true; break;
                case 2: arcs = new[] { new[] { -140f, -75f, 1f }, new[] { -175f, -75f, 0.9f }, new[] { -178f, -130f, 0.4f } }; reversed = true; break;
                default: arcs = new[] { new[] { -60f, 5f, 1f }, new[] { -95f, 5f, 0.9f }, new[] { -98f, -30f, 0.4f } }; reversed = true; break;
            }
            foreach (float[] arc in arcs) a.Trails.Add(CrescentTrail(arc[0], arc[1], arc[2], reversed, 4f));
        }
        return Finish("PlayerSword", "AttackSword", results, true);
    }

    public static string PlayerSpin()
    {
        var results = new ActionResult[4];
        for (int d = 0; d < 4; d++)
        {
            Rig own = GetRig(d);
            var a = results[d] = new ActionResult { Action = "AttackSpin", TrailName = "AttackSpinTrail", Shape = 'C', TrailPpu = 25f, TrailInFront = d < 2 };
            Pose[] poses = SwordPoses(d);
            a.Frames.Add(Compose(own, poses[0], false));
            a.Frames.Add(Compose(own, poses[1], false));
            for (int k = 0; k < 4; k++)
            {
                Rig body = GetRig((d + k) % 4);
                Color[] frame = Compose(body, SpinPose(body), false);
                // Put the foreign body on the own feet row and under the own feet.
                int dx = Mathf.RoundToInt(own.FootX - body.FootX), dy = own.Lowest - body.Lowest;
                if (k > 0) frame = Translate(frame, dx, dy);
                a.Frames.Add(frame);
            }
            a.Frames.Add(Compose(own, poses[4], false));
            a.Frames.Add(Compose(own, poses[5], false));
            a.Active.AddRange(new[] { false, false, true, true, true, true, false, false });
            a.TrailIndex.AddRange(new[] { -1, -1, 0, 1, 2, 3, 4, -1 });
            for (int k = 0; k < 4; k++) a.Trails.Add(RingTrail(DirAngle[d], 90f * (k + 1), 1f, 4f));
            a.Trails.Add(RingTrail(DirAngle[d], 360f, 0.35f, 4f));
        }
        return Finish("PlayerSpin", "AttackSpin", results, false);
    }

    public static string PlayerIce()
    {
        var results = new ActionResult[4];
        for (int d = 0; d < 4; d++)
        {
            Rig r = GetRig(d);
            var a = results[d] = new ActionResult { Action = "AttackIce", TrailName = "AttackIceTrail", Shape = 'I', TrailPpu = 12.5f, TrailInFront = d < 2 };
            float rad = DirAngle[d] * Mathf.Deg2Rad;
            Vector2 dir = V(Mathf.Cos(rad), Mathf.Sin(rad));
            float sign = dir.x >= 0 ? 1f : -1f;
            float armAngle = Mathf.Repeat(DirAngle[d] - r.ForearmIdle + 180f, 360f) - 180f;
            float[] push = { -12, -24, 14, 26, 8, 0 };
            float[] leans = { -6, -12, 10, 16, 8, 2 };
            float[] spear = { 0.8f, 1f, 1f, 1f, 0.8f, 0.35f };
            for (int f = 0; f < 6; f++)
            {
                var pose = new Pose { Angle = armAngle, Shift = dir * push[f], Lean = leans[f] * sign, Behind = false };
                Color[] frame = Compose(r, pose, true);
                Vector2 pivot = r.Elbow + pose.Shift + V(LeanAt(pose.Lean, r.Elbow.y), 0);
                Vector2 hand = pivot + (Vector2)(Quaternion.Euler(0, 0, pose.Angle) * r.HandFromElbow);
                DrawSpear(frame, hand, dir, 500f * spear[f]);
                a.Frames.Add(frame);
                a.Active.Add(f == 2 || f == 3);
            }
            a.TrailIndex.AddRange(new[] { -1, -1, 0, 1, 2, -1 });
            a.Trails.Add(FrostTrail(dir, 0.55f, 1f, 8f));
            a.Trails.Add(FrostTrail(dir, 1f, 1f, 8f));
            a.Trails.Add(FrostTrail(dir, 1f, 0.4f, 8f));
        }
        return Finish("PlayerIce", "AttackIce", results, true);
    }

    public static string PlayerHit()
    {
        var results = new ActionResult[4];
        for (int d = 0; d < 4; d++)
        {
            Rig r = GetRig(d);
            var a = results[d] = new ActionResult { Action = "Hit", Shape = ' ' };
            float back = Mathf.Cos(DirAngle[d] * Mathf.Deg2Rad) >= 0 ? -1f : 1f; // away from where the entity looks
            Vector2 pivot = V(r.FootX, r.Lowest);
            float[] angles = { 10f, 5f }, shifts = { 14f, 7f };
            for (int f = 0; f < 2; f++)
            {
                a.Frames.Add(Warp(r.Idle, pivot, back * angles[f], V(back * shifts[f], 0), 1f, 1f));
                a.TrailIndex.Add(-1);
                a.Active.Add(false);
            }
        }
        return Finish("PlayerHit", "Hit", results, false);
    }

    // Whole-sprite warp into a 2048 canvas whose centre is the source centre, so a lying body is never clipped.
    private const int Wide = 2048;
    private static readonly StringBuilder Extra = new StringBuilder();
    private static Color[] WarpWide(Color[] source, Vector2 pivot, float angle, Vector2 shift, float dark, float alpha = 1f)
    {
        var result = new Color[Wide * Wide];
        float rad = angle * Mathf.Deg2Rad, cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
        int off = (Wide - Size) / 2;
        for (int y = 0; y < Wide; y++)
        for (int x = 0; x < Wide; x++)
        {
            float ox = x - off - shift.x - pivot.x, oy = y - off - shift.y - pivot.y;
            Color c = Sample(source, pivot.x + ox * cos + oy * sin, pivot.y - ox * sin + oy * cos);
            if (c.a <= 0f) continue;
            result[y * Wide + x] = new Color(c.r * dark, c.g * dark, c.b * dark, c.a * alpha);
        }
        return result;
    }

    public static string PlayerDeath()
    {
        var results = new ActionResult[4];
        for (int d = 0; d < 4; d++)
        {
            Rig r = GetRig(d);
            var a = results[d] = new ActionResult { Action = "Death", Shape = ' ' };
            float back = Mathf.Cos(DirAngle[d] * Mathf.Deg2Rad) >= 0 ? -1f : 1f;
            Vector2 pivot = V(r.FootX, r.Lowest);
            int idleBottom = LowestOpaque(r.Idle);
            int off = (Wide - Size) / 2;
            float[] angles = { 15f, 35f, 60f, 78f, 86f }, sag = { 0f, 2f, 5f, 9f, 13f }, dark = { 1f, 0.95f, 0.88f, 0.8f, 0.7f };
            float[] centring = { 0f, 0f, 0f, 0.5f, 1f };
            for (int f = 0; f < 5; f++)
            {
                Color[] wide = WarpWide(r.Idle, pivot, back * angles[f], V(0f, -sag[f]), dark[f]);
                int minX = Wide, maxX = -1, maxY = -1;
                for (int y = 0; y < Wide; y++)
                for (int x = 0; x < Wide; x++)
                    if (wide[y * Wide + x].a > 0.02f) { if (x < minX) minX = x; if (x > maxX) maxX = x; if (y > maxY) maxY = y; }
                // Keep the feet where they stand while the body fits; the last frames centre the corpse on the root.
                float centreShift = Size / 2f - ((minX + maxX) / 2f - off);
                int dx = Mathf.RoundToInt(centreShift * centring[f]);
                int fix = 0;
                if (minX - off + dx < 6) fix = 6 - (minX - off + dx);
                else if (maxX - off + dx > Size - 7) fix = Size - 7 - (maxX - off + dx);
                dx += fix;
                // The lying body must not sink under the ground line of Idle: lift it so its lowest row matches.
                int dy = Mathf.Min(0, idleBottom - (maxY - off));
                var frame = new Color[Size * Size];
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int sx = x + off - dx, sy = y + off - dy;
                    if (sx >= 0 && sx < Wide && sy >= 0 && sy < Wide) frame[y * Size + x] = wide[sy * Wide + sx];
                }
                a.Frames.Add(frame);
                a.TrailIndex.Add(-1);
                a.Active.Add(false);
                Extra.AppendLine(string.Format("Death {0} f{1}: bbox x {2}..{3} (width {4}), dx {5}", DirNames[d], f, minX - off + dx, maxX - off + dx, maxX - minX, dx));
            }
        }
        return Finish("PlayerDeath", "Death", results, false);
    }

    // ---------------------------------------------------------------- player integration (step 3)
    // Entries: Clips (20 player clips), Controllers (player controller states), Config (Config_TechnicalPrototype_Player_Animation),
    // Prefab (player prefab: clock, Trail, references). Each is idempotent.

    private const string ClipsDir = Root + "Animations/Clips/";
    private const string ControllerPath = Root + "Animations/AnimatorController_Player_Movement.controller";
    private const string ConfigPath = Root + "Configs/Config_TechnicalPrototype_Player_Animation.asset";
    private const string PrefabPath = Root + "Prefabs/Prefab_Player_NetworkEntity.prefab";
    private const float ClipRate = 12f;

    // Action, frame count, trail folder suffix, trail frame count and per-frame trail index (-1: no trail).
    private static readonly string[] PlayerActions = { "AttackSword", "AttackSpin", "AttackIce", "Hit", "Death" };
    private static readonly int[] PlayerFrameCounts = { 6, 8, 6, 2, 5 };
    private static readonly int[][] PlayerTrailIndex =
    {
        new[] { -1, -1, 0, 1, 2, -1 },
        new[] { -1, -1, 0, 1, 2, 3, 4, -1 },
        new[] { -1, -1, 0, 1, 2, -1 },
        null,
        null
    };
    private static readonly int[] PlayerTrailCounts = { 3, 5, 3, 0, 0 };

    private static Sprite LoadSprite(string path)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null) throw new InvalidOperationException("Missing sprite " + path);
        return sprite;
    }

    public static string Clips()
    {
        var report = new StringBuilder();
        Directory.CreateDirectory(Path.GetFullPath(ClipsDir));
        for (int a = 0; a < PlayerActions.Length; a++)
        for (int d = 0; d < 4; d++)
        {
            string action = PlayerActions[a], dir = DirNames[d];
            int frames = PlayerFrameCounts[a];
            string path = ClipsDir + "Animation_Player_" + action + "_" + dir + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            bool isNew = clip == null;
            if (isNew) clip = new AnimationClip();
            else clip.ClearCurves();
            clip.frameRate = ClipRate;
            clip.wrapMode = WrapMode.Once;
            clip.name = "Animation_Player_" + action + "_" + dir;

            // One key per frame: Unity adds one frame to the length of a sprite clip, so the clip length is frames / rate
            // and frame f owns the normalized range [f / frames, (f + 1) / frames).
            var keys = new ObjectReferenceKeyframe[frames];
            for (int f = 0; f < frames; f++)
                keys[f] = new ObjectReferenceKeyframe
                {
                    time = f / ClipRate,
                    value = LoadSprite(string.Format("{0}{1}{2}/Sprite_Player_{1}_{2}_{3:D3}.png", FramesRoot, action, dir, f))
                };
            AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys);

            int[] trailIndex = PlayerTrailIndex[a];
            if (trailIndex != null)
            {
                string trail = action + "Trail";
                int trailCount = PlayerTrailCounts[a];
                var trailKeys = new ObjectReferenceKeyframe[frames];
                var enabled = new AnimationCurve();
                for (int f = 0; f < frames; f++)
                {
                    int index = trailIndex[f];
                    int shown = Mathf.Clamp(index, 0, trailCount - 1);
                    trailKeys[f] = new ObjectReferenceKeyframe
                    {
                        time = f / ClipRate,
                        value = LoadSprite(string.Format("{0}{1}{2}/Sprite_Player_{1}_{2}_{3:D3}.png", FramesRoot, trail, dir, shown))
                    };
                    enabled.AddKey(new Keyframe(f / ClipRate, index >= 0 ? 1f : 0f));
                }
                for (int k = 0; k < enabled.length; k++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(enabled, k, AnimationUtility.TangentMode.Constant);
                    AnimationUtility.SetKeyRightTangentMode(enabled, k, AnimationUtility.TangentMode.Constant);
                }
                AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("Trail", typeof(SpriteRenderer), "m_Sprite"), trailKeys);
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Trail", typeof(SpriteRenderer), "m_Enabled"), enabled);
                // The trail is drawn in front of the body for the south directions and behind it for the north ones.
                var order = new AnimationCurve(new Keyframe(0f, d < 2 ? 11f : 9f));
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Trail", typeof(SpriteRenderer), "m_SortingOrder"), order);
            }

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            settings.loopBlend = false;
            settings.startTime = 0f;
            settings.stopTime = frames / ClipRate;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            if (isNew) AssetDatabase.CreateAsset(clip, path);
            else EditorUtility.SetDirty(clip);
            report.AppendLine(string.Format("{0}: {1} frames, length {2:0.###}s{3}", clip.name, frames, clip.length, isNew ? " (new)" : ""));
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return report.ToString();
    }

    private static Vector2 BlendPosition(int d)
    {
        switch (d)
        {
            case 0: return new Vector2(1f, -1f);  // SouthEast
            case 1: return new Vector2(-1f, -1f); // SouthWest
            case 2: return new Vector2(-1f, 1f);  // NorthWest
            default: return new Vector2(1f, 1f);  // NorthEast
        }
    }

    public static string Controllers()
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null) throw new InvalidOperationException("Missing controller " + ControllerPath);
        if (!controller.parameters.Any(p => p.name == "AttackClip")) controller.AddParameter("AttackClip", AnimatorControllerParameterType.Int);
        if (!controller.parameters.Any(p => p.name == "ActionTime")) controller.AddParameter("ActionTime", AnimatorControllerParameterType.Float);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;

        // Rebuild only the new states; Idle, Locomotion and Dodge are never touched.
        foreach (ChildAnimatorState child in machine.states.ToArray())
        {
            if (Array.IndexOf(PlayerActions, child.state.name) < 0) continue;
            foreach (AnimatorStateTransition t in machine.anyStateTransitions.ToArray())
                if (t.destinationState == child.state) machine.RemoveAnyStateTransition(t);
            if (child.state.motion is BlendTree oldTree) AssetDatabase.RemoveObjectFromAsset(oldTree);
            machine.RemoveState(child.state);
        }

        for (int a = 0; a < PlayerActions.Length; a++)
        {
            string action = PlayerActions[a];
            AnimatorState state = machine.AddState(action, new Vector3(520f, 140f + a * 60f, 0f));
            state.writeDefaultValues = true;
            state.timeParameterActive = true;
            state.timeParameter = "ActionTime";
            var tree = new BlendTree { name = action + " Directional", blendType = BlendTreeType.SimpleDirectional2D, blendParameter = "DirectionX", blendParameterY = "DirectionY", useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(tree, controller);
            for (int d = 0; d < 4; d++)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipsDir + "Animation_Player_" + action + "_" + DirNames[d] + ".anim");
                if (clip == null) throw new InvalidOperationException("Run Clips first: missing clip " + action + " " + DirNames[d]);
                tree.AddChild(clip, BlendPosition(d));
            }
            state.motion = tree;

            AnimatorStateTransition transition = machine.AddAnyStateTransition(state);
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = 0f;
            transition.offset = 0f;
            transition.canTransitionToSelf = false;
            transition.interruptionSource = TransitionInterruptionSource.None;
            if (a < 3)
            {
                transition.AddCondition(AnimatorConditionMode.Equals, (int)3, "MovementState");
                transition.AddCondition(AnimatorConditionMode.Equals, a + 1, "AttackClip");
            }
            else
            {
                transition.AddCondition(AnimatorConditionMode.Equals, action == "Death" ? 4 : 5, "MovementState");
            }
        }
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return "controller states: " + string.Join(", ", machine.states.Select(s => s.state.name));
    }

    public static string Config()
    {
        var config = AssetDatabase.LoadAssetAtPath<CombatAnimationConfig>(ConfigPath);
        if (config == null)
        {
            config = ScriptableObject.CreateInstance<CombatAnimationConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
        }
        var serialized = new SerializedObject(config);
        SerializedProperty clips = serialized.FindProperty("_actionClips");
        int[][] values = { new[] { 1, 1, 2, 2, 2 }, new[] { 2, 2, 2, 4, 2 }, new[] { 3, 3, 2, 2, 2 } };
        clips.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            SerializedProperty element = clips.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("_actionId").intValue = values[i][0];
            element.FindPropertyRelative("_animatorClipIndex").intValue = values[i][1];
            element.FindPropertyRelative("_preparationFrames").intValue = values[i][2];
            element.FindPropertyRelative("_activeFrames").intValue = values[i][3];
            element.FindPropertyRelative("_recoveryFrames").intValue = values[i][4];
        }
        serialized.FindProperty("_hitFrames").intValue = 2;
        serialized.FindProperty("_deathFrames").intValue = 5;
        serialized.FindProperty("_deathClipPortion").floatValue = 0.75f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();
        return "config written: " + ConfigPath;
    }

    public static string Prefab()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var config = AssetDatabase.LoadAssetAtPath<CombatAnimationConfig>(ConfigPath);
            if (config == null) throw new InvalidOperationException("Run Config first");
            var clock = root.GetComponent<CombatAnimationClockComponent>();
            if (clock == null) clock = root.AddComponent<CombatAnimationClockComponent>();
            var so = new SerializedObject(clock);
            so.FindProperty("_config").objectReferenceValue = config;
            so.FindProperty("_health").objectReferenceValue = root.GetComponentInChildren<CombatHealthComponent>();
            so.FindProperty("_hitReaction").objectReferenceValue = root.GetComponentInChildren<CombatHitReactionComponent>();
            so.FindProperty("_feedback").objectReferenceValue = root.GetComponentInChildren<CombatHitFeedbackComponent>();
            so.ApplyModifiedPropertiesWithoutUndo();

            var entity = new SerializedObject(root.GetComponent<ProjectCore.TechnicalPrototype.PlayerNetworkEntityComponent>());
            entity.FindProperty("_combatAnimationClockComponent").objectReferenceValue = clock;
            entity.ApplyModifiedPropertiesWithoutUndo();
            var mediator = new SerializedObject(root.GetComponentInChildren<ProjectCore.TechnicalPrototype.PlayerMediatorComponent>());
            mediator.FindProperty("_animationClock").objectReferenceValue = clock;
            mediator.ApplyModifiedPropertiesWithoutUndo();

            Transform visual = root.transform.Find("Visual");
            Transform trail = visual.Find("Trail");
            if (trail == null)
            {
                var go = new GameObject("Trail");
                trail = go.transform;
                trail.SetParent(visual, false);
            }
            trail.localPosition = new Vector3(0f, -2.6667f, 0f);
            trail.localRotation = Quaternion.identity;
            trail.localScale = Vector3.one;
            var renderer = trail.GetComponent<SpriteRenderer>();
            if (renderer == null) renderer = trail.gameObject.AddComponent<SpriteRenderer>();
            renderer.enabled = false;
            renderer.sortingOrder = 11;
            renderer.sprite = null;
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            return "prefab saved";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ---------------------------------------------------------------- enemy frames (step 4)

    private const string EnemyRoot = "Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Enemy/Assets/";
    private const string EnemyFramesRoot = EnemyRoot + "Animations/Frames/";
    private const string EnemySourceDir = ".ai/evidence/tg-22-combat-system/FEAT-013/source/";
    private const int EnemySourceSize = 1254;
    private static readonly string[] EnemySourceNames = { "DownRight", "DownLeft", "UpLeft", "UpRight" }; // ordered like DirNames

    // A front limb: weight 0 at Elbow rising to 1 at Tip, limited to a capsule of half-width Width (1024 px).
    private struct Limb { public Vector2 Elbow, Tip; public float Width; }

    private class EnemyRig
    {
        public int D;
        public Color[] Idle;
        public int Lowest;
        public float FootX;
        public Vector2 Dir;     // facing on screen (diagonal, y down)
        public float Back;      // -1 when the enemy looks to the right, +1 to the left
        public Limb[] Limbs;
    }

    private static readonly Dictionary<int, EnemyRig> EnemyRigs = new Dictionary<int, EnemyRig>();

    // Limb given in source (1254) pixels.
    private static Limb Arm(float ex, float ey, float tx, float ty, float width)
    {
        float k = Size / (float)EnemySourceSize;
        return new Limb { Elbow = V(ex * k, ey * k), Tip = V(tx * k, ty * k), Width = width * k };
    }

    private static EnemyRig GetEnemyRig(int d)
    {
        EnemyRig cached;
        if (EnemyRigs.TryGetValue(d, out cached)) return cached;
        var r = new EnemyRig { D = d };
        r.Idle = LoadEnemyIdle(d);
        float rad = DirAngle[d] * Mathf.Deg2Rad;
        r.Dir = V(Mathf.Cos(rad), Mathf.Sin(rad));
        r.Back = r.Dir.x >= 0f ? -1f : 1f;
        int minX = Size, maxX = -1, maxY = -1;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
            if (r.Idle[y * Size + x].a > 0.5f)
            {
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
        r.Lowest = maxY;
        r.FootX = (minX + maxX) / 2f;
        switch (d)
        {
            case 0: r.Limbs = new[] { Arm(760, 580, 870, 790, 70), Arm(520, 600, 580, 850, 80) }; break;
            case 1: r.Limbs = new[] { Arm(480, 570, 370, 790, 70), Arm(730, 600, 675, 850, 80) }; break;
            case 2: r.Limbs = new[] { Arm(470, 640, 300, 650, 110) }; break;
            default: r.Limbs = new[] { Arm(770, 610, 900, 730, 100) }; break;
        }
        EnemyRigs[d] = r;
        return r;
    }

    // White background removal: flood fill from the border over near-white pixels, enclosed white pockets of a
    // reasonable size, a soft alpha band against the light halo, colour decontamination, then scaling to the 1024 canvas.
    private static Color[] LoadEnemyIdle(int d)
    {
        string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", EnemySourceDir + "Sprite_Enemy_Idle_" + EnemySourceNames[d] + ".png"));
        int n = EnemySourceSize;
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.LoadImage(File.ReadAllBytes(path));
        if (texture.width != n || texture.height != n) throw new InvalidOperationException("Unexpected source size " + texture.width + "x" + texture.height);
        Color[] bottomUp = texture.GetPixels();
        UnityEngine.Object.DestroyImmediate(texture);
        var src = new Color[n * n];
        for (int y = 0; y < n; y++) Array.Copy(bottomUp, (n - 1 - y) * n, src, y * n, n);

        var bg = new bool[n * n];
        var stack = new Stack<int>();
        Func<int, float, bool> white = (i, level) => Mathf.Min(src[i].r, Mathf.Min(src[i].g, src[i].b)) >= level;
        for (int x = 0; x < n; x++) { Seed(src, bg, stack, x, white); Seed(src, bg, stack, (n - 1) * n + x, white); }
        for (int y = 0; y < n; y++) { Seed(src, bg, stack, y * n, white); Seed(src, bg, stack, y * n + n - 1, white); }
        Flood(bg, stack, n, white, 0.94f, src);

        // Enclosed near-white pockets (between claws, inside chain links) are background too when they are big enough.
        var seen = new bool[n * n];
        for (int i = 0; i < n * n; i++)
        {
            if (bg[i] || seen[i] || !white(i, 0.965f)) continue;
            var pocket = new List<int>();
            var work = new Stack<int>();
            work.Push(i); seen[i] = true;
            while (work.Count > 0)
            {
                int j = work.Pop();
                pocket.Add(j);
                int jx = j % n, jy = j / n;
                if (jx > 0) TryPush(seen, bg, work, j - 1, white, 0.965f);
                if (jx < n - 1) TryPush(seen, bg, work, j + 1, white, 0.965f);
                if (jy > 0) TryPush(seen, bg, work, j - n, white, 0.965f);
                if (jy < n - 1) TryPush(seen, bg, work, j + n, white, 0.965f);
            }
            if (pocket.Count >= 120) foreach (int j in pocket) bg[j] = true;
        }

        // Soft band: within 2 px of the background a pixel keeps only the part of its colour that is not white.
        var band = new bool[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            if (!bg[y * n + x]) continue;
            for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int xx = x + dx, yy = y + dy;
                if (xx >= 0 && yy >= 0 && xx < n && yy < n && !bg[yy * n + xx]) band[yy * n + xx] = true;
            }
        }
        var cut = new Color[n * n];
        for (int i = 0; i < n * n; i++)
        {
            if (bg[i]) continue;
            Color c = src[i];
            if (band[i])
            {
                float minChannel = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                float a = Mathf.Clamp01((0.985f - minChannel) / (0.985f - 0.72f));
                if (a < 0.04f) continue;
                c = new Color(Mathf.Clamp01((c.r - (1f - a)) / a), Mathf.Clamp01((c.g - (1f - a)) / a), Mathf.Clamp01((c.b - (1f - a)) / a), a);
            }
            else c.a = 1f;
            cut[i] = c;
        }

        var result = new Color[Size * Size];
        float k = n / (float)Size;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            // Area-weighted sample of the source footprint of the output pixel, premultiplied.
            float x0 = x * k, x1 = (x + 1) * k, y0 = y * k, y1 = (y + 1) * k;
            Vector4 sum = Vector4.zero;
            float area = 0f;
            for (int sy = Mathf.FloorToInt(y0); sy < Mathf.Min(n, Mathf.CeilToInt(y1)); sy++)
            for (int sx = Mathf.FloorToInt(x0); sx < Mathf.Min(n, Mathf.CeilToInt(x1)); sx++)
            {
                float w = (Mathf.Min(x1, sx + 1) - Mathf.Max(x0, sx)) * (Mathf.Min(y1, sy + 1) - Mathf.Max(y0, sy));
                Color c = cut[sy * n + sx];
                sum += new Vector4(c.r * c.a, c.g * c.a, c.b * c.a, c.a) * w;
                area += w;
            }
            result[y * Size + x] = sum.w <= 0.0001f ? Color.clear : new Color(sum.x / sum.w, sum.y / sum.w, sum.z / sum.w, sum.w / area);
        }
        return result;
    }

    private static void Seed(Color[] src, bool[] bg, Stack<int> stack, int i, Func<int, float, bool> white)
    {
        if (!bg[i] && white(i, 0.94f)) { bg[i] = true; stack.Push(i); }
    }

    private static void Flood(bool[] bg, Stack<int> stack, int n, Func<int, float, bool> white, float level, Color[] src)
    {
        while (stack.Count > 0)
        {
            int i = stack.Pop();
            int x = i % n, y = i / n;
            if (x > 0 && !bg[i - 1] && white(i - 1, level)) { bg[i - 1] = true; stack.Push(i - 1); }
            if (x < n - 1 && !bg[i + 1] && white(i + 1, level)) { bg[i + 1] = true; stack.Push(i + 1); }
            if (y > 0 && !bg[i - n] && white(i - n, level)) { bg[i - n] = true; stack.Push(i - n); }
            if (y < n - 1 && !bg[i + n] && white(i + n, level)) { bg[i + n] = true; stack.Push(i + n); }
        }
    }

    private static void TryPush(bool[] seen, bool[] bg, Stack<int> work, int i, Func<int, float, bool> white, float level)
    {
        if (!seen[i] && !bg[i] && white(i, level)) { seen[i] = true; work.Push(i); }
    }

    private static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    private static float LimbWeight(Limb l, Vector2 p)
    {
        Vector2 axis = l.Tip - l.Elbow;
        float len = axis.magnitude;
        Vector2 a = axis / len;
        Vector2 rel = p - l.Elbow;
        float along = Vector2.Dot(rel, a), perp = Mathf.Abs(rel.x * a.y - rel.y * a.x);
        if (along <= 0f) return 0f;
        float t = Mathf.Clamp01(along / len);
        float wAlong = t * t * (3f - 2f * t);
        float beyond = Mathf.Max(0f, along - len);
        float fade = 1f - Smooth(0.15f * len, 0.45f * len, beyond);
        float wPerp = 1f - Smooth(l.Width * 0.8f, l.Width * 1.4f, perp);
        return wAlong * fade * wPerp;
    }

    // Limb warp: the whole sprite moves by body, each front limb additionally moves along the facing by armOffset
    // (weight 0 at the elbow, 1 at the paw) and grows about its tip by zoom. No cut, no hole, no detached limb.
    private static Color[] LimbWarp(EnemyRig r, float armOffset, float zoom, Vector2 body)
    {
        var result = new Color[Size * Size];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            Vector2 q = V(x, y) - body;
            foreach (Limb limb in r.Limbs)
            {
                float w = LimbWeight(limb, q);
                if (w <= 0f) continue;
                q -= r.Dir * (armOffset * w);
                Vector2 tip = limb.Tip + r.Dir * armOffset;
                q = tip + (q - tip) / (1f + w * zoom);
            }
            result[y * Size + x] = Sample(r.Idle, q.x, q.y);
        }
        return result;
    }

    // Rotation about pivot (positive clockwise), scale su along axis and sv across it, shift, darkening, opacity.
    private static Color[] Affine(Color[] source, Vector2 pivot, float angle, Vector2 axis, float su, float sv, Vector2 shift, float dark, float alpha)
    {
        var result = new Color[Size * Size];
        Vector2 u = axis.normalized, v = V(-u.y, u.x);
        float rad = angle * Mathf.Deg2Rad, cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            float ox = x - shift.x - pivot.x, oy = y - shift.y - pivot.y;
            float rx = ox * cos + oy * sin, ry = -ox * sin + oy * cos;
            float a = (rx * u.x + ry * u.y) / su, b = (rx * v.x + ry * v.y) / sv;
            Color c = Sample(source, pivot.x + a * u.x + b * v.x, pivot.y + a * u.y + b * v.y);
            if (c.a <= 0f) continue;
            result[y * Size + x] = new Color(c.r * dark, c.g * dark, c.b * dark, c.a * alpha);
        }
        return result;
    }

    // Three curved claw scratches across the facing at the hitbox distance (0.55 units = 367 px), sweeping sideways.
    private static Color[] ClawTrail(Vector2 dir, float reach, float strength)
    {
        var result = new Color[TrailSize * TrailSize];
        Vector2 side = V(-dir.y, dir.x);
        const float scale = 4f, d0 = 360f, spacing = 46f, bulge = 80f;
        float half = 250f * reach;
        for (int y = 0; y < TrailSize; y++)
        for (int x = 0; x < TrailSize; x++)
        {
            Vector2 p = V((x + 0.5f - TrailSize / 2f) * scale, (y + 0.5f - TrailSize / 2f) * scale);
            float v = Vector2.Dot(p, dir), s = Vector2.Dot(p, side);
            if (Mathf.Abs(s) > half) continue;
            float u = s / half;
            float best = 0f;
            for (int k = -1; k <= 1; k++)
            {
                float centre = d0 + k * spacing + bulge * (1f - u * u);
                float halfWidth = 3f + 15f * (1f - Mathf.Pow(Mathf.Abs(u), 1.6f));
                float dist = Mathf.Abs(v - centre);
                if (dist > halfWidth) continue;
                float c = 1f - dist / halfWidth;
                best = Mathf.Max(best, Mathf.Pow(c, 0.7f) * (0.45f + 0.55f * (u + 1f) / 2f));
            }
            if (best <= 0f) continue;
            Color color = Color.Lerp(new Color(0.8f, 0.12f, 0.1f), new Color(1f, 0.95f, 0.88f), Mathf.Pow(best, 1.5f));
            color.a = Mathf.Clamp01(strength * best * 1.2f);
            result[y * TrailSize + x] = color;
        }
        return result;
    }

    // Speed lines streaming back from the body along the facing.
    private static Color[] SpeedTrail(Vector2 dir, float length, float strength)
    {
        var result = new Color[TrailSize * TrailSize];
        Vector2 side = V(-dir.y, dir.x);
        Vector2 centre = V(0f, -200f); // roughly the body centre relative to the entity root
        float[] offsets = { -170f, -105f, -45f, 20f, 85f, 150f };
        float[] lengths = { 430f, 600f, 520f, 640f, 480f, 380f };
        float[] starts = { 120f, 60f, 130f, 40f, 100f, 150f };
        const float scale = 4f;
        for (int y = 0; y < TrailSize; y++)
        for (int x = 0; x < TrailSize; x++)
        {
            Vector2 q = V((x + 0.5f - TrailSize / 2f) * scale, (y + 0.5f - TrailSize / 2f) * scale) - centre;
            float v = Vector2.Dot(q, dir), s = Vector2.Dot(q, side);
            float best = 0f;
            for (int j = 0; j < offsets.Length; j++)
            {
                float along = -v - starts[j], len = lengths[j] * length;
                if (along < 0f || along > len) continue;
                float t = along / len;
                float halfWidth = 9f * (1f - 0.5f * t) + 2f;
                float dist = Mathf.Abs(s - offsets[j]);
                if (dist > halfWidth) continue;
                best = Mathf.Max(best, (1f - dist / halfWidth) * Mathf.Pow(1f - t, 1.3f));
            }
            if (best <= 0f) continue;
            Color color = Color.Lerp(new Color(0.7f, 0.82f, 1f), Color.white, best);
            color.a = Mathf.Clamp01(strength * best * 1.1f);
            result[y * TrailSize + x] = color;
        }
        return result;
    }

    public static string EnemyIdle()
    {
        var results = new ActionResult[4];
        for (int d = 0; d < 4; d++)
        {
            EnemyRig r = GetEnemyRig(d);
            var a = results[d] = new ActionResult { Action = "Idle", Shape = ' ' };
            a.Frames.Add(r.Idle);
            a.TrailIndex.Add(-1);
            a.Active.Add(false);
        }
        return FinishEnemy("EnemyIdle", "Idle", results);
    }

    public static string EnemyAttack()
    {
        var results = new ActionResult[4];
        float[] arm = { -30f, -60f, 60f, 110f, 50f, 10f };
        float[] body = { -8f, -16f, 14f, 24f, 10f, 2f };
        float[] zoom = { 0f, 0f, 0.08f, 0.14f, 0.05f, 0f };
        for (int d = 0; d < 4; d++)
        {
            EnemyRig r = GetEnemyRig(d);
            var a = results[d] = new ActionResult { Action = "Attack", TrailName = "AttackTrail", Shape = 'E', TrailPpu = 25f, TrailInFront = d < 2 };
            float zoomScale = r.Dir.y > 0f ? 1f : 0.4f; // away from the camera the paw does not grow
            for (int f = 0; f < 6; f++)
            {
                a.Frames.Add(LimbWarp(r, arm[f], zoom[f] * zoomScale, V(Mathf.Sign(r.Dir.x) * body[f], 0f)));
                a.Active.Add(f == 2 || f == 3);
            }
            a.TrailIndex.AddRange(new[] { -1, -1, 0, 1, 2, -1 });
            a.Trails.Add(ClawTrail(r.Dir, 0.65f, 0.8f));
            a.Trails.Add(ClawTrail(r.Dir, 1f, 1f));
            a.Trails.Add(ClawTrail(r.Dir, 1f, 0.35f));
        }
        return FinishEnemy("EnemyAttack", "Attack", results);
    }

    public static string EnemyDash()
    {
        var results = new ActionResult[4];
        // Crouch (vertical squash, tilt back), then a stretched lunge along the facing, then recovery.
        bool[] alongFacing = { false, false, true, true, true, false };
        float[] su = { 0.93f, 0.86f, 1.12f, 1.24f, 1.07f, 0.97f };
        float[] sv = { 1.02f, 1.05f, 0.96f, 0.92f, 0.98f, 1.01f };
        float[] tilt = { 4f, 8f, -6f, -9f, -3f, 0f };      // positive: back, negative: forward
        float[] shift = { 6f, 12f, -14f, -26f, -8f, 0f };  // positive: back, negative: forward
        for (int d = 0; d < 4; d++)
        {
            EnemyRig r = GetEnemyRig(d);
            var a = results[d] = new ActionResult { Action = "AttackDash", TrailName = "AttackDashTrail", Shape = 'D', TrailPpu = 25f, TrailInFront = false };
            Vector2 pivot = V(r.FootX, r.Lowest);
            for (int f = 0; f < 6; f++)
            {
                Vector2 axis = alongFacing[f] ? r.Dir : V(0f, 1f);
                a.Frames.Add(Affine(r.Idle, pivot, r.Back * tilt[f], axis, su[f], sv[f], V(r.Back * shift[f], 0f), 1f, 1f));
                a.Active.Add(f == 2 || f == 3);
            }
            a.TrailIndex.AddRange(new[] { -1, -1, 0, 1, -1, -1 });
            a.Trails.Add(SpeedTrail(r.Dir, 0.7f, 0.85f));
            a.Trails.Add(SpeedTrail(r.Dir, 1f, 1f));
        }
        return FinishEnemy("EnemyDash", "AttackDash", results);
    }

    public static string EnemyHit()
    {
        var results = new ActionResult[4];
        for (int d = 0; d < 4; d++)
        {
            EnemyRig r = GetEnemyRig(d);
            var a = results[d] = new ActionResult { Action = "Hit", Shape = ' ' };
            Vector2 pivot = V(r.FootX, r.Lowest);
            float[] angles = { 10f, 5f }, shifts = { 14f, 7f };
            for (int f = 0; f < 2; f++)
            {
                a.Frames.Add(Warp(r.Idle, pivot, r.Back * angles[f], V(r.Back * shifts[f], 0f), 1f, 1f));
                a.TrailIndex.Add(-1);
                a.Active.Add(false);
            }
        }
        return FinishEnemy("EnemyHit", "Hit", results);
    }

    public static string EnemyDeath()
    {
        var results = new ActionResult[4];
        for (int d = 0; d < 4; d++)
        {
            EnemyRig r = GetEnemyRig(d);
            var a = results[d] = new ActionResult { Action = "Death", Shape = ' ' };
            Vector2 pivot = V(r.FootX, r.Lowest);
            int off = (Wide - Size) / 2;
            float[] angles = { 15f, 35f, 60f, 78f, 86f }, sag = { 0f, 2f, 5f, 9f, 13f }, dark = { 1f, 0.95f, 0.88f, 0.8f, 0.7f };
            float[] alpha = { 1f, 1f, 1f, 0.6f, 0.3f };
            float[] centring = { 0f, 0f, 0f, 0.5f, 1f };
            for (int f = 0; f < 5; f++)
            {
                Color[] wide = WarpWide(r.Idle, pivot, r.Back * angles[f], V(0f, -sag[f]), dark[f], alpha[f]);
                int minX = Wide, maxX = -1, maxY = -1;
                for (int y = 0; y < Wide; y++)
                for (int x = 0; x < Wide; x++)
                    if (wide[y * Wide + x].a > 0.02f) { if (x < minX) minX = x; if (x > maxX) maxX = x; if (y > maxY) maxY = y; }
                float centreShift = Size / 2f - ((minX + maxX) / 2f - off);
                int dx = Mathf.RoundToInt(centreShift * centring[f]);
                int fix = 0;
                if (minX - off + dx < 6) fix = 6 - (minX - off + dx);
                else if (maxX - off + dx > Size - 7) fix = Size - 7 - (maxX - off + dx);
                dx += fix;
                int dy = Mathf.Min(0, r.Lowest - (maxY - off));
                var frame = new Color[Size * Size];
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int sx = x + off - dx, sy = y + off - dy;
                    if (sx >= 0 && sx < Wide && sy >= 0 && sy < Wide) frame[y * Size + x] = wide[sy * Wide + sx];
                }
                a.Frames.Add(frame);
                a.TrailIndex.Add(-1);
                a.Active.Add(false);
                Extra.AppendLine(string.Format("EnemyDeath {0} f{1}: bbox x {2}..{3} (width {4}), dx {5}", DirNames[d], f, minX - off + dx, maxX - off + dx, maxX - minX, dx));
            }
        }
        return FinishEnemy("EnemyDeath", "Death", results);
    }

    // Debug: limb weights as a red overlay on the Idle sprites (one sheet, four directions).
    public static string EnemyLimbDebug()
    {
        const int cell = 512;
        var sheet = new Color[cell * 4 * cell];
        for (int d = 0; d < 4; d++)
        {
            EnemyRig r = GetEnemyRig(d);
            for (int y = 0; y < cell; y++)
            for (int x = 0; x < cell; x++)
            {
                Vector2 p = V(x * 2f, y * 2f);
                Color c = new Color(0.45f, 0.45f, 0.45f, 1f);
                c = Over(r.Idle[(int)p.y * Size + (int)p.x], c);
                float w = 0f;
                foreach (Limb l in r.Limbs) w = Mathf.Max(w, LimbWeight(l, p));
                c = Color.Lerp(c, Color.red, w * 0.7f);
                if (Mathf.Abs(p.y - r.Lowest) < 2f) c = Color.green;
                sheet[y * cell * 4 + d * cell + x] = c;
            }
        }
        string dirPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", EvidenceDir));
        Directory.CreateDirectory(dirPath);
        string file = Path.Combine(dirPath, "debug_EnemyLimbs.png");
        SavePng(file, sheet, cell * 4, cell);
        return file;
    }

    private static int LowestAbove(Color[] pixels, float threshold)
    {
        for (int y = Size - 1; y >= 0; y--)
        for (int x = 0; x < Size; x++)
            if (pixels[y * Size + x].a > threshold) return y;
        return -1;
    }

    private static string FinishEnemy(string entry, string frameName, ActionResult[] results)
    {
        var report = new StringBuilder();
        var created = new List<string>();
        for (int d = 0; d < 4; d++)
        {
            string name = DirNames[d];
            ActionResult a = results[d];
            EnemyRig r = GetEnemyRig(d);
            string frameDir = EnemyFramesRoot + frameName + name;
            Directory.CreateDirectory(frameDir);
            for (int f = 0; f < a.Frames.Count; f++)
            {
                string path = string.Format("{0}/Sprite_Enemy_{1}_{2}_{3:D3}.png", frameDir, frameName, name, f);
                SavePng(path, Downsample(a.Frames[f], Size, OutputSize), OutputSize, OutputSize);
                created.Add(path);
                int lowest = LowestAbove(a.Frames[f], 0.15f);
                report.AppendLine(string.Format("{0} {1} {2}: lowest row {3} (idle {4}, delta {5})", name, frameName, f, lowest, r.Lowest, lowest - r.Lowest));
            }
            if (a.Trails.Count > 0)
            {
                string trailDir = EnemyFramesRoot + a.TrailName + name;
                Directory.CreateDirectory(trailDir);
                for (int t = 0; t < a.Trails.Count; t++)
                {
                    string path = string.Format("{0}/Sprite_Enemy_{1}_{2}_{3:D3}.png", trailDir, a.TrailName, name, t);
                    SavePng(path, a.Trails[t], TrailSize, TrailSize);
                    created.Add(path);
                }
            }
        }
        AssetDatabase.Refresh();
        string idleSource = FramesRoot + "IdleSouthEast/Sprite_Player_Idle_SouthEast_000.png";
        foreach (string path in created)
        {
            bool trail = path.Contains("Trail");
            ApplyImport(idleSource, path, trail ? results[0].TrailPpu : 50f * 512f / OutputSize);
        }
        AssetDatabase.SaveAssets();
        string sheet = SaveContactSheet(entry, results, d => GetEnemyRig(d).Idle, d => GetEnemyRig(d).Lowest);
        string extra = Extra.ToString(); Extra.Length = 0;
        return string.Format("entry {0}: {1} PNG written, sheet {2}\n{3}{4}", entry, created.Count, sheet, report, extra);
    }

    // ---------------------------------------------------------------- enemy integration (step 5)

    private const string EnemyClipsDir = EnemyRoot + "Animations/Clips/";
    private const string EnemyControllerPath = EnemyRoot + "Animations/AnimatorController_Enemy_Entity.controller";
    private const string EnemyConfigPath = EnemyRoot + "Configs/Config_TechnicalPrototype_Enemy_Animation.asset";
    private const string EnemyPrefabPath = EnemyRoot + "Prefabs/Prefab_Enemy_NetworkEntity.prefab";
    private const string DashEnemyPrefabPath = EnemyRoot + "Prefabs/Prefab_Enemy_Dash_NetworkEntity.prefab";

    private static readonly string[] EnemyActions = { "Idle", "Attack", "AttackDash", "Hit", "Death" };
    private static readonly int[] EnemyFrameCounts = { 1, 6, 6, 2, 5 };
    private static readonly int[][] EnemyTrailIndex = { null, new[] { -1, -1, 0, 1, 2, -1 }, new[] { -1, -1, 0, 1, -1, -1 }, null, null };
    private static readonly int[] EnemyTrailCounts = { 0, 3, 2, 0, 0 };

    public static string EnemyClips()
    {
        var report = new StringBuilder();
        Directory.CreateDirectory(Path.GetFullPath(EnemyClipsDir));
        AssetDatabase.Refresh();
        for (int a = 0; a < EnemyActions.Length; a++)
        for (int d = 0; d < 4; d++)
        {
            string action = EnemyActions[a], dir = DirNames[d];
            int frames = EnemyFrameCounts[a];
            string path = EnemyClipsDir + "Animation_Enemy_" + action + "_" + dir + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            bool isNew = clip == null;
            if (isNew) clip = new AnimationClip(); else clip.ClearCurves();
            clip.frameRate = ClipRate;
            clip.wrapMode = WrapMode.Once;
            clip.name = "Animation_Enemy_" + action + "_" + dir;

            var keys = new ObjectReferenceKeyframe[frames];
            for (int f = 0; f < frames; f++)
                keys[f] = new ObjectReferenceKeyframe
                {
                    time = f / ClipRate,
                    value = LoadSprite(string.Format("{0}{1}{2}/Sprite_Enemy_{1}_{2}_{3:D3}.png", EnemyFramesRoot, action, dir, f))
                };
            AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys);

            int[] trailIndex = EnemyTrailIndex[a];
            if (trailIndex != null)
            {
                string trail = action + "Trail";
                var trailKeys = new ObjectReferenceKeyframe[frames];
                var enabled = new AnimationCurve();
                for (int f = 0; f < frames; f++)
                {
                    int index = trailIndex[f];
                    int shown = Mathf.Clamp(index, 0, EnemyTrailCounts[a] - 1);
                    trailKeys[f] = new ObjectReferenceKeyframe
                    {
                        time = f / ClipRate,
                        value = LoadSprite(string.Format("{0}{1}{2}/Sprite_Enemy_{1}_{2}_{3:D3}.png", EnemyFramesRoot, trail, dir, shown))
                    };
                    enabled.AddKey(new Keyframe(f / ClipRate, index >= 0 ? 1f : 0f));
                }
                for (int k = 0; k < enabled.length; k++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(enabled, k, AnimationUtility.TangentMode.Constant);
                    AnimationUtility.SetKeyRightTangentMode(enabled, k, AnimationUtility.TangentMode.Constant);
                }
                AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("Trail", typeof(SpriteRenderer), "m_Sprite"), trailKeys);
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Trail", typeof(SpriteRenderer), "m_Enabled"), enabled);
                // Claws in front of the body for the south directions, behind it for the north; speed lines always behind.
                float order = action == "AttackDash" ? 9f : (d < 2 ? 11f : 9f);
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Trail", typeof(SpriteRenderer), "m_SortingOrder"), new AnimationCurve(new Keyframe(0f, order)));
            }

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            settings.loopBlend = false;
            settings.startTime = 0f;
            settings.stopTime = frames / ClipRate;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            if (isNew) AssetDatabase.CreateAsset(clip, path); else EditorUtility.SetDirty(clip);
            report.AppendLine(string.Format("{0}: {1} frames, length {2:0.###}s{3}", clip.name, frames, clip.length, isNew ? " (new)" : ""));
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return report.ToString();
    }

    public static string EnemyController()
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(EnemyControllerPath);
        if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(EnemyControllerPath);
        foreach (string name in new[] { "EntityState" })
            if (!controller.parameters.Any(p => p.name == name)) controller.AddParameter(name, AnimatorControllerParameterType.Int);
        foreach (string name in new[] { "DirectionX", "DirectionY", "ActionTime" })
            if (!controller.parameters.Any(p => p.name == name)) controller.AddParameter(name, AnimatorControllerParameterType.Float);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach (ChildAnimatorState child in machine.states.ToArray())
        {
            foreach (AnimatorStateTransition t in machine.anyStateTransitions.ToArray())
                if (t.destinationState == child.state) machine.RemoveAnyStateTransition(t);
            if (child.state.motion is BlendTree old) AssetDatabase.RemoveObjectFromAsset(old);
            machine.RemoveState(child.state);
        }

        // Action -> EntityState value (EnemyEntityState): Idle 0 and 1, Dash 2, Death 3, Attack 4, Hit 5.
        for (int a = 0; a < EnemyActions.Length; a++)
        {
            string action = EnemyActions[a];
            string stateName = action == "AttackDash" ? "Dash" : action;
            AnimatorState state = machine.AddState(stateName, new Vector3(520f, 40f + a * 60f, 0f));
            state.writeDefaultValues = true;
            if (action != "Idle")
            {
                state.timeParameterActive = true;
                state.timeParameter = "ActionTime";
            }
            var tree = new BlendTree { name = stateName + " Directional", blendType = BlendTreeType.SimpleDirectional2D, blendParameter = "DirectionX", blendParameterY = "DirectionY", useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(tree, controller);
            for (int d = 0; d < 4; d++)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(EnemyClipsDir + "Animation_Enemy_" + action + "_" + DirNames[d] + ".anim");
                if (clip == null) throw new InvalidOperationException("Run EnemyClips first: missing clip " + action + " " + DirNames[d]);
                tree.AddChild(clip, BlendPosition(d));
            }
            state.motion = tree;
            if (action == "Idle") machine.defaultState = state;

            AnimatorStateTransition transition = machine.AddAnyStateTransition(state);
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = 0f;
            transition.offset = 0f;
            transition.canTransitionToSelf = false;
            transition.interruptionSource = TransitionInterruptionSource.None;
            switch (action)
            {
                case "Idle": transition.AddCondition(AnimatorConditionMode.Less, 2, "EntityState"); break;
                case "AttackDash": transition.AddCondition(AnimatorConditionMode.Equals, 2, "EntityState"); break;
                case "Death": transition.AddCondition(AnimatorConditionMode.Equals, 3, "EntityState"); break;
                case "Attack": transition.AddCondition(AnimatorConditionMode.Equals, 4, "EntityState"); break;
                default: transition.AddCondition(AnimatorConditionMode.Equals, 5, "EntityState"); break;
            }
        }
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return "controller states: " + string.Join(", ", machine.states.Select(s => s.state.name)) + "; default " + machine.defaultState.name;
    }

    public static string EnemyConfig()
    {
        var config = AssetDatabase.LoadAssetAtPath<CombatAnimationConfig>(EnemyConfigPath);
        if (config == null)
        {
            config = ScriptableObject.CreateInstance<CombatAnimationConfig>();
            AssetDatabase.CreateAsset(config, EnemyConfigPath);
        }
        var serialized = new SerializedObject(config);
        SerializedProperty clips = serialized.FindProperty("_actionClips");
        int[][] values = { new[] { 100, 1, 2, 2, 2 }, new[] { 101, 2, 2, 2, 2 } };
        clips.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            SerializedProperty element = clips.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("_actionId").intValue = values[i][0];
            element.FindPropertyRelative("_animatorClipIndex").intValue = values[i][1];
            element.FindPropertyRelative("_preparationFrames").intValue = values[i][2];
            element.FindPropertyRelative("_activeFrames").intValue = values[i][3];
            element.FindPropertyRelative("_recoveryFrames").intValue = values[i][4];
        }
        serialized.FindProperty("_hitFrames").intValue = 2;
        serialized.FindProperty("_deathFrames").intValue = 5;
        serialized.FindProperty("_deathClipPortion").floatValue = 0.75f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();
        return "config written: " + EnemyConfigPath;
    }

    public static string EnemyPrefabs()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(EnemyPrefabPath);
        try
        {
            var config = AssetDatabase.LoadAssetAtPath<CombatAnimationConfig>(EnemyConfigPath);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(EnemyControllerPath);
            if (config == null || controller == null) throw new InvalidOperationException("Run EnemyConfig and EnemyController first");
            var clock = root.GetComponent<CombatAnimationClockComponent>();
            if (clock == null) clock = root.AddComponent<CombatAnimationClockComponent>();
            var so = new SerializedObject(clock);
            so.FindProperty("_config").objectReferenceValue = config;
            so.FindProperty("_health").objectReferenceValue = root.GetComponentInChildren<CombatHealthComponent>();
            so.FindProperty("_hitReaction").objectReferenceValue = root.GetComponentInChildren<CombatHitReactionComponent>();
            so.FindProperty("_feedback").objectReferenceValue = root.GetComponentInChildren<CombatHitFeedbackComponent>();
            so.ApplyModifiedPropertiesWithoutUndo();

            Transform visual = root.transform.Find("Visual");
            var animator = visual.GetComponent<Animator>();
            if (animator == null) animator = visual.gameObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            var presenter = visual.GetComponent<ProjectCore.TechnicalPrototype.EnemyAnimatorComponent>();
            if (presenter == null) presenter = visual.gameObject.AddComponent<ProjectCore.TechnicalPrototype.EnemyAnimatorComponent>();
            var presenterSo = new SerializedObject(presenter);
            presenterSo.FindProperty("_animator").objectReferenceValue = animator;
            presenterSo.FindProperty("_animationClock").objectReferenceValue = clock;
            presenterSo.ApplyModifiedPropertiesWithoutUndo();

            var entity = new SerializedObject(root.GetComponent<ProjectCore.TechnicalPrototype.EnemyNetworkEntityComponent>());
            entity.FindProperty("_combatAnimationClockComponent").objectReferenceValue = clock;
            entity.FindProperty("_enemyAnimatorComponent").objectReferenceValue = presenter;
            entity.ApplyModifiedPropertiesWithoutUndo();

            var body = visual.GetComponent<SpriteRenderer>();
            body.sprite = LoadSprite(EnemyFramesRoot + "IdleSouthWest/Sprite_Enemy_Idle_SouthWest_000.png");
            body.color = Color.white;

            Transform trail = visual.Find("Trail");
            if (trail == null)
            {
                var go = new GameObject("Trail");
                trail = go.transform;
                trail.SetParent(visual, false);
            }
            trail.localPosition = new Vector3(0f, -2.6667f, 0f);
            trail.localRotation = Quaternion.identity;
            trail.localScale = Vector3.one;
            var renderer = trail.GetComponent<SpriteRenderer>();
            if (renderer == null) renderer = trail.gameObject.AddComponent<SpriteRenderer>();
            renderer.enabled = false;
            renderer.sortingOrder = 11;
            renderer.sprite = null;
            PrefabUtility.SaveAsPrefabAsset(root, EnemyPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        GameObject dash = PrefabUtility.LoadPrefabContents(DashEnemyPrefabPath);
        try
        {
            dash.transform.Find("Visual").GetComponent<SpriteRenderer>().color = new Color(0.6f, 0.8f, 1f, 1f);
            PrefabUtility.SaveAsPrefabAsset(dash, DashEnemyPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(dash);
        }
        return "enemy prefabs saved";
    }

    // ---------------------------------------------------------------- output

    private static string Finish(string entry, string frameName, ActionResult[] results, bool checkLost)
    {
        var report = new StringBuilder();
        var created = new List<string>();
        for (int d = 0; d < 4; d++)
        {
            string name = DirNames[d];
            ActionResult a = results[d];
            Rig r = GetRig(d);
            string frameDir = FramesRoot + frameName + name;
            Directory.CreateDirectory(frameDir);
            for (int f = 0; f < a.Frames.Count; f++)
            {
                string path = string.Format("{0}/Sprite_Player_{1}_{2}_{3:D3}.png", frameDir, frameName, name, f);
                SavePng(path, Downsample(a.Frames[f], Size, OutputSize), OutputSize, OutputSize);
                created.Add(path);
                bool own = !(a.Action == "AttackSpin" && f >= 2 && f <= 5);
                int lowest = a.Action == "Death" ? LowestOpaque(a.Frames[f]) : LowestRow(a.Frames[f], r);
                string lost = checkLost && own ? ", lost pixels below hips " + LostPixels(r, a.Frames[f]) : "";
                string feet = a.Action == "Death"
                    ? string.Format("lowest opaque row {0} (idle foot row {1})", lowest, r.Lowest)
                    : string.Format("foot row {0} (idle {1}, delta {2})", lowest, r.Lowest, lowest - r.Lowest);
                report.AppendLine(string.Format("{0} {1} {2}: {3}{4}", name, frameName, f, feet, lost));
            }
            if (a.Trails.Count > 0)
            {
                string trailDir = FramesRoot + a.TrailName + name;
                Directory.CreateDirectory(trailDir);
                for (int t = 0; t < a.Trails.Count; t++)
                {
                    string path = string.Format("{0}/Sprite_Player_{1}_{2}_{3:D3}.png", trailDir, a.TrailName, name, t);
                    SavePng(path, a.Trails[t], TrailSize, TrailSize);
                    created.Add(path);
                }
            }
        }
        AssetDatabase.Refresh();
        string idleSource = FramesRoot + "IdleSouthEast/Sprite_Player_Idle_SouthEast_000.png";
        foreach (string path in created)
        {
            bool trail = path.Contains("Trail");
            ApplyImport(idleSource, path, trail ? results[0].TrailPpu : 50f * 512f / OutputSize);
        }
        AssetDatabase.SaveAssets();
        string sheet = SaveContactSheet(entry, results, d => GetRig(d).Idle, d => GetRig(d).Lowest);
        string extra = Extra.ToString(); Extra.Length = 0;
        return string.Format("entry {0}: {1} PNG written, sheet {2}\n{3}{4}", entry, created.Count, sheet, report, extra);
    }

    private static void ApplyImport(string sourcePath, string path, float pixelsPerUnit)
    {
        var source = (TextureImporter)AssetImporter.GetAtPath(sourcePath);
        var target = (TextureImporter)AssetImporter.GetAtPath(path);
        var settings = new TextureImporterSettings();
        source.ReadTextureSettings(settings);
        settings.spritePixelsPerUnit = pixelsPerUnit;
        settings.mipmapEnabled = false;
        target.SetTextureSettings(settings);
        TextureImporterPlatformSettings def = source.GetDefaultPlatformTextureSettings();
        def.maxTextureSize = 512;
        target.SetPlatformTextureSettings(def);
        TextureImporterPlatformSettings standalone = source.GetPlatformTextureSettings("Standalone");
        standalone.maxTextureSize = 512;
        target.SetPlatformTextureSettings(standalone);
        target.SaveAndReimport();
    }

    // Per direction a row: Idle first, then all frames with their trail, the entity root (magenta), the Idle foot row
    // (green line), and the hitbox outline of the profile on Active frames (red).
    private static string SaveContactSheet(string entry, ActionResult[] results, Func<int, Color[]> idleOf, Func<int, int> lowestOf)
    {
        const int cell = 300;
        const float span = 1400f, originX = -250f, originY = -80f;
        float step = span / cell;
        int columns = results.Max(a => a.Frames.Count) + 1;
        int width = cell * columns, height = cell * 4;
        var sheet = new Color[width * height];
        for (int d = 0; d < 4; d++)
        {
            ActionResult a = results[d];
            int idleLowest = lowestOf(d);
            float rad = DirAngle[d] * Mathf.Deg2Rad;
            Vector2 dir = V(Mathf.Cos(rad), Mathf.Sin(rad));
            for (int n = 0; n <= a.Frames.Count; n++)
            {
                Color[] frame = n == 0 ? idleOf(d) : a.Frames[n - 1];
                int trail = n == 0 ? -1 : a.TrailIndex[n - 1];
                bool active = n > 0 && a.Active[n - 1];
                for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                {
                    float fx = originX + x * step, fy = originY + y * step;
                    Color c = new Color(0.45f, 0.45f, 0.45f, 1f);
                    Color body = fx >= 0 && fy >= 0 && fx < Size && fy < Size ? frame[(int)fy * Size + (int)fx] : Color.clear;
                    Color trailPixel = Color.clear;
                    if (trail >= 0)
                    {
                        float scale = 100f / a.TrailPpu;
                        int tx = Mathf.FloorToInt((fx - RootPoint.x) / scale) + TrailSize / 2, ty = Mathf.FloorToInt((fy - RootPoint.y) / scale) + TrailSize / 2;
                        if (tx >= 0 && ty >= 0 && tx < TrailSize && ty < TrailSize) trailPixel = a.Trails[trail][ty * TrailSize + tx];
                    }
                    if (a.TrailInFront) { c = Over(body, c); c = Over(trailPixel, c); }
                    else { c = Over(trailPixel, c); c = Over(body, c); }
                    float cx = fx - RootPoint.x, cy = fy - RootPoint.y;
                    if (Mathf.Abs(fy - idleLowest) < step * 0.6f) c = Color.Lerp(c, Color.green, 0.7f);
                    if ((cx * cx + cy * cy) < 12f * 12f * step) c = Color.magenta;
                    if (active)
                    {
                        bool on = false;
                        if (a.Shape == 'S') on = Mathf.Abs(Mathf.Max(Mathf.Abs(cx - 433f * 0.7071f * Mathf.Sign(dir.x)), Mathf.Abs(cy - 433f * 0.7071f * Mathf.Sign(dir.y))) - 267f) < step; // box 0.8 x 0.8, rotation 45 + facing 45 = axis aligned
                        else if (a.Shape == 'E' || a.Shape == 'D')
                        {
                            float reach = a.Shape == 'E' ? 367f : 133f; // hitbox offset 0.55 / 0.2 units, radius 0.45 units (666.7 px per unit)
                            float hx = cx - dir.x * reach, hy = cy - dir.y * reach;
                            on = Mathf.Abs(Mathf.Sqrt(hx * hx + hy * hy) - 300f) < step;
                        }
                        else if (a.Shape == 'C') on = Mathf.Abs(Mathf.Sqrt(cx * cx + cy * cy) - 600f) < step;
                        else if (a.Shape == 'I')
                        {
                            float along = cx * dir.x + cy * dir.y, perp = Mathf.Abs(cx * dir.y - cy * dir.x);
                            on = along > 67f && along < 1133f && Mathf.Abs(perp - 100f) < step;
                        }
                        if (on) c = Color.red;
                    }
                    if (x == 0 || y == 0) c = Color.black;
                    sheet[(d * cell + y) * width + n * cell + x] = c;
                }
            }
        }
        string dirPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", EvidenceDir));
        Directory.CreateDirectory(dirPath);
        string file = Path.Combine(dirPath, "contact_" + entry + ".png");
        SavePng(file, sheet, width, height);
        return file;
    }
}
