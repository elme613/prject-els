using System;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>転職で進化したスキルの飛び道具と、幻影の剣のメッシュ。どれも暗い場所でも見えるよう、自分で光る面だけで組む。</summary>
internal static class SkillMeshes
{
    /// <summary>幻影の剣の刃の長さと幅の半分。大剣の刃（<see cref="ChibiBodyMeshes"/>）に揃える。</summary>
    public const float PhantomLength = ChibiBodyMeshes.SwordGuardY - ChibiBodyMeshes.SwordTipY;
    public const float PhantomHalfWidth = 0.13f;

    /// <summary>大剣に重ねる幻影の刃。原点が鍔、切っ先が -Y。色と透け方はシェーダーが決める。</summary>
    public static ArrayMesh BuildPhantomBlade()
    {
        var b = new LowPolyMeshBuilder(96) { ValueJitter = 0f, HueJitter = 0f };
        b.At(Vector3.Zero, new Vector3(180f, 90f, 0f));
        AddBlade(b, [(0f, 0.1f), (0.1f, PhantomHalfWidth), (PhantomLength * 0.82f, PhantomHalfWidth), (PhantomLength, 0.004f)], 0.034f, Colors.White, Colors.White);
        return b.Build();
    }

    /// <summary>切っ先が -Z を向く、長さの半分が1の光の剣。厚みは X で、横から見ると刃の面が見える。</summary>
    public static ArrayMesh BuildLightSword(Color blade, Color edge, Color trim)
    {
        var b = new LowPolyMeshBuilder(91) { ValueJitter = 0.05f, Glowing = true };

        // +Y を切っ先にして組み、飛ぶ向きへ倒す。
        b.At(Vector3.Zero, new Vector3(-90f, 0f, 0f));
        AddBlade(b, [(-0.42f, 0.15f), (-0.3f, 0.19f), (0.62f, 0.17f), (1f, 0.004f)], 0.055f, blade, edge);
        b.Box(new Vector3(0f, -0.46f, 0f), new Vector3(0.13f, 0.09f, 0.66f), trim, 0.02f);
        b.Loft(6, trim.Darkened(0.35f), [new(-0.88f, 0.045f, 0.045f), new(-0.5f, 0.05f, 0.05f)]);
        b.Icosphere(new Vector3(0f, -0.92f, 0f), Vector3.One * 0.075f, trim);
        return b.Build();
    }

    /// <summary>地面から突き出す剣の柱。高さの半分が1で、根元に結晶が散る。</summary>
    public static ArrayMesh BuildSwordPillar(Color blade, Color edge)
    {
        var b = new LowPolyMeshBuilder(92) { ValueJitter = 0.06f, Glowing = true };
        AddBlade(b, [(-1f, 0.24f), (0.38f, 0.29f), (1f, 0.004f)], 0.09f, blade, edge);
        for (var i = 0; i < 7; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / 7f);
            var outward = new Vector3(cos, 0f, sin);
            var side = new Vector3(-sin, 0f, cos) * 0.09f;
            var root = new Vector3(0f, -1f, 0f) + (outward * 0.16f);
            var tip = root + (outward * 0.3f) + (Vector3.Up * (i % 2 == 0 ? 0.62f : 0.36f));
            b.Triangle(root - side, root + side, tip, i % 2 == 0 ? blade : edge);
            b.Triangle(root - (outward * 0.09f), root + (outward * 0.09f), tip, blade);
        }

        return b.Build();
    }

    /// <summary>ふくらんだ側が -Z を向く、高さの半分が1の三日月の斬撃波。</summary>
    public static ArrayMesh BuildCrescent(Color body, Color edge)
    {
        var b = new LowPolyMeshBuilder(93) { ValueJitter = 0.06f, Glowing = true };
        const int Segments = 12;
        foreach (var x in (ReadOnlySpan<int>)[-1, 1])
        {
            for (var i = 0; i < Segments; i++)
            {
                var (outer0, middle0, inner0) = GetSection(i, x);
                var (outer1, middle1, inner1) = GetSection(i + 1, x);
                b.Quad(outer0, outer1, middle1, middle0, edge);
                b.Quad(middle0, middle1, inner1, inner0, body);
            }
        }

        return b.Build();

        static (Vector3 Outer, Vector3 Middle, Vector3 Inner) GetSection(int index, int side)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.DegToRad(Mathf.Lerp(-82f, 82f, index / (float)Segments)));
            var thickness = Mathf.Max(cos - 0.13f, 0f);
            var outer = new Vector3(0f, sin, 0.3f - (cos * 0.85f));
            var inner = new Vector3(0f, sin * 0.93f, outer.Z + (thickness * 0.62f));
            return (outer, outer.Lerp(inner, 0.34f) + (Vector3.Right * (side * 0.09f * thickness)), inner);
        }
    }

    /// <summary>横を向いた5つの角の星。中心から角までが1。</summary>
    public static ArrayMesh BuildStar(Color bright, Color shade)
    {
        var b = new LowPolyMeshBuilder(94) { ValueJitter = 0.04f, Glowing = true };
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            var center = Vector3.Right * (side * 0.3f);
            for (var i = 0; i < 10; i++)
            {
                b.Triangle(center, GetCorner(i), GetCorner(i + 1), i % 2 == 0 ? bright : shade);
            }
        }

        return b.Build();

        static Vector3 GetCorner(int index)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * index / 10f);
            return new Vector3(0f, cos, sin) * (index % 2 == 0 ? 1f : 0.45f);
        }
    }

    /// <summary>-Z へ飛ぶ、長さの半分が1の太い槍の矢。</summary>
    public static ArrayMesh BuildLance(Color shaft, Color head)
    {
        var b = new LowPolyMeshBuilder(95) { ValueJitter = 0.05f, Glowing = true };
        b.At(Vector3.Zero, new Vector3(-90f, 0f, 0f));
        b.Loft(8, shaft, [new(-0.95f, 0.05f, 0.05f), new(-0.1f, 0.075f, 0.075f), new(0.05f, 0.24f, 0.24f, Color: head), new(0.2f, 0.2f, 0.2f, Color: head), new(1f, 0.005f, 0.005f)]);
        for (var i = 0; i < 4; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * (i + 0.5f) / 4f);
            var outward = new Vector3(cos, 0f, sin);
            b.Triangle(new Vector3(0f, -0.45f, 0f) + (outward * 0.06f), new Vector3(0f, -0.85f, 0f) + (outward * 0.05f), new Vector3(0f, -1f, 0f) + (outward * 0.34f), head);
        }

        return b.Build();
    }

    /// <summary>地面から噴き上がる柱。高さの半分が1、根元の半径はおよそ0.5。</summary>
    public static ArrayMesh BuildPillar(Color core, Color flame, int seed)
    {
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.1f, HueJitter = 0.02f, Glowing = true };
        b.Loft(7, core, [new(-1f, 0.34f, 0.34f), new(-0.5f, 0.24f, 0.24f), new(0.15f, 0.2f, 0.2f), new(0.6f, 0.11f, 0.11f), new(1f, 0.005f, 0.005f)]);
        for (var i = 0; i < 9; i++)
        {
            // 芯を包む炎の舌。1枚おきに高さを変えて、縁を不揃いにする。
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / 9f);
            var outward = new Vector3(cos, 0f, sin);
            var side = new Vector3(-sin, 0f, cos) * 0.2f;
            var root = new Vector3(0f, -1f, 0f) + (outward * 0.46f);
            var tip = (outward * 0.3f) + (Vector3.Up * ((i % 3) switch { 0 => 0.55f, 1 => -0.1f, _ => 0.2f }));
            b.Quad(root - side, root.Lerp(tip, 0.45f) - (side * 0.8f) + (outward * 0.06f), tip, root.Lerp(tip, 0.45f) + (side * 0.8f) + (outward * 0.06f), flame);
            b.Triangle(root - side, root + side, root.Lerp(tip, 0.45f) + (outward * 0.06f), flame);
        }

        return b.Build();
    }

    /// <summary>+Y が切っ先の両刃。中央の面と刃先の面で色を変える。</summary>
    /// <param name="profile">根元から切っ先までの、高さと幅の半分。</param>
    private static void AddBlade(LowPolyMeshBuilder b, ReadOnlySpan<(float Y, float Half)> profile, float ridge, Color blade, Color edge)
    {
        for (var i = 0; i + 1 < profile.Length; i++)
        {
            var (y0, w0) = profile[i];
            var (y1, w1) = profile[i + 1];
            foreach (var x in (ReadOnlySpan<int>)[-1, 1])
            {
                Vector3 Core(float z, float y, float w) => new(x * (w > 0.01f ? ridge : 0.002f), y, z * w * 0.55f);
                b.Quad(Core(-1, y0, w0), Core(1, y0, w0), Core(1, y1, w1), Core(-1, y1, w1), blade);
                b.Quad(Core(1, y0, w0), new(0f, y0, w0), new(0f, y1, w1), Core(1, y1, w1), edge);
                b.Quad(Core(-1, y0, w0), new(0f, y0, -w0), new(0f, y1, -w1), Core(-1, y1, w1), edge);
            }
        }
    }
}
