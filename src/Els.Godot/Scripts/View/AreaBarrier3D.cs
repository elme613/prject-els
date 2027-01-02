using System;
using System.Collections.Generic;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 移動範囲の端を塞ぐ障害物。尖らせた丸太の柵・石垣・瓦礫・重なる大岩と、先の道を隠す木々でできている。
/// 戦闘ステージでは左右に1つずつ置き、エリアロックで端が動けば、沈んで新しい端にせり上がる。
/// 休憩マップとショップは、同じ障害物を <see cref="Build"/> で自分の囲いとして組み立てる。
/// </summary>
public partial class AreaBarrier3D : Node3D
{
    /// <summary>沈みきって、木の先まで地面に隠れる深さ(m)と、沈むかせり上がるまでの秒数。</summary>
    private const float SinkDepth = 9f;
    private const float SinkSeconds = 0.45f;

    /// <summary>種から決まる形は変わらないので、置き直すたびに作らず使い回す。</summary>
    private static readonly Dictionary<(string Name, int Variant), ArrayMesh> Meshes = [];

    /// <summary>今立っている端の位置(s)。まだ組み立てていなければ null。</summary>
    private float? _builtS;

    /// <summary>せり上がり具合（0〜1）。</summary>
    private float _rise = 1f;

    /// <summary>範囲の外側の向き。右の壁なら +1、左の壁なら -1。</summary>
    public int Outward { get; init; } = 1;

    /// <summary>今の壁を捨て、次の <see cref="Render"/> で演出なしに組み直す。ステージか戦闘を替えたときに呼ぶ。</summary>
    public void Reset()
    {
        _builtS = null;
        Visible = false;
    }

    /// <param name="s">移動範囲の端の位置。前回と違えば、そこへ壁を移す。</param>
    public void Render(Stage3D stage, float s, float delta)
    {
        Visible = true;
        if (_builtS is null)
        {
            Rebuild(stage, s);
            _rise = 1f;
        }
        else if (_builtS != s)
        {
            _rise = Mathf.MoveToward(_rise, 0f, delta / SinkSeconds);
            if (_rise <= 0f)
            {
                Rebuild(stage, s);
            }
        }
        else
        {
            _rise = Mathf.MoveToward(_rise, 1f, delta / SinkSeconds);
        }

        Position = Vector3.Down * (SinkDepth * (1f - Mathf.SmoothStep(0f, 1f, _rise)));
    }

    private void Rebuild(Stage3D stage, float s)
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        // 松明は、朝の森では灯さない。
        Build(this, stage, SceneryShader.CreateMaterial(stage.Theme, colorDepth: 1.22f), s, Outward, lit: !ReferenceEquals(stage.Theme, StageTheme.Morning));
        _builtS = s;
    }

    /// <summary>端を塞ぐ囲い。手前から順に、尖らせた丸太の柵・石垣・重なる大岩を、通路の幅いっぱいに並べる。</summary>
    /// <param name="end">移動範囲の端(s)。</param>
    /// <param name="outward">外側の向き。</param>
    /// <param name="lit">内側の松明に火を灯すか。</param>
    internal static void Build(Node3D parent, Stage3D stage, Material paint, float end, int outward, bool lit)
    {
        Place("Barricade", outward, () => BuildBarricade(outward), 0f, 0f);

        ReadOnlySpan<(float Out, float Lateral, float Scale, float Lift)> rocks =
        [
            (2.3f, 0.7f, 1.05f, 0f), (2.5f, -1.1f, 1.35f, 0f), (2.4f, -3.1f, 1.5f, 0f), (4f, 0.2f, 1.6f, 0f), (4.2f, -2.2f, 1.95f, 0f),
            (3.4f, -4.8f, 1.7f, 0f), (5.9f, -0.4f, 2.1f, 0.1f), (6.1f, -3.6f, 2.5f, 0.1f), (8.2f, -1.6f, 2.8f, 0.1f), (8.6f, -5.2f, 2.7f, 0.1f),
        ];
        for (var i = 0; i < rocks.Length; i++)
        {
            var (distance, lateral, scale, lift) = rocks[i];
            var seed = 520 + (i % 4);
            var rock = Place("Boulder", seed, () => BuildRock(seed), distance, lateral, yaw: (i * 77f) + (outward * 40f), scale: scale);
            rock.Position += Vector3.Up * lift;
        }

        Place("Wall", outward, () => SceneryMeshes.BuildWall(540 + outward), 1.75f, -3.9f, yaw: 78f * outward, scale: 1.2f);
        Place("Rubble", 0, () => SceneryMeshes.BuildRubble(232), 1.5f, 0.9f, yaw: 30f, scale: 0.9f);

        // 囲いが闇に沈まないよう、内側に松明を1本立てる。
        var post = Place("Torch", 0, BuildTorch, -0.35f, -2.5f);
        if (lit)
        {
            RestCamp3D.AddFlame(post, new Vector3(0f, 1.55f, 0f), new Vector3(0.13f, 0.48f, 0.13f), new Color("ff6a18"), new Color("ffc04a"), 1.5f, outward * 2.3f);
            post.AddChild(new OmniLight3D
            {
                Name = "TorchLight", Position = new Vector3(0f, 1.9f, 0.7f), LightColor = RestCamp3D.FireColor, LightEnergy = 2.2f, LightSpecular = 0.1f, OmniRange = 5.5f, ShadowEnabled = false,
            });
        }

        // 岩の向こうの通路にも木を立て、先へ続く道を見せない。
        for (var i = 0; i < 6; i++)
        {
            var index = i;
            Place(
                "BarrierTree", i, () => index % 2 == 0 ? SceneryMeshes.BuildConifer(130 + index) : SceneryMeshes.BuildTree(110 + index),
                5.2f + (i * 1.5f), (i % 3 * -1.7f) - 0.2f, yaw: i * 65f, scale: 1.05f + (i % 3 * 0.15f));
        }

        // distance は、端から外側への距離。
        MeshInstance3D Place(string name, int variant, Func<ArrayMesh> build, float distance, float lateral, float yaw = 0f, float scale = 1f)
        {
            if (!Meshes.TryGetValue((name, variant), out var mesh))
            {
                mesh = build();
                Meshes.Add((name, variant), mesh);
            }

            return RestCamp3D.Place(parent, stage, name, mesh, paint, end + (outward * distance), lateral, yaw, scale);
        }
    }

    /// <summary>内側へ尖った先を向けて斜めに立てた丸太と、それをつなぐ横木。</summary>
    private static ArrayMesh BuildBarricade(int outward)
    {
        var b = RestCamp3D.CreateWoodBuilder(840 + outward);
        for (var i = 0; i < 7; i++)
        {
            var z = 1.35f - (i * 0.8f);
            var lean = 0.5f + (i % 3 * 0.12f);
            RestCamp3D.AddLog(b, new Vector3(1.15f * outward, -0.2f, z + 0.1f), new Vector3((1.15f - lean) * outward, 1.5f + (i % 2 * 0.28f), z - 0.06f), 0.13f, sharp: true);
        }

        RestCamp3D.AddLog(b, new Vector3(1.02f * outward, 0.55f, 1.75f), new Vector3(1.02f * outward, 0.62f, -4f), 0.1f, sharp: false);
        RestCamp3D.AddLog(b, new Vector3(0.86f * outward, 1.05f, 1.7f), new Vector3(0.86f * outward, 0.98f, -4f), 0.09f, sharp: false);
        return b.Build();
    }

    private static ArrayMesh BuildTorch()
    {
        var b = RestCamp3D.CreateWoodBuilder(845);
        RestCamp3D.AddLog(b, new Vector3(0f, -0.2f, 0f), new Vector3(0f, 1.5f, 0f), 0.07f, sharp: false);
        b.Loft(7, new Color("4a3c38"), [new(1.42f, 0.09f, 0.09f), new(1.56f, 0.15f, 0.15f), new(1.6f, 0.1f, 0.1f)]);
        return b.Build();
    }

    /// <summary>苔のない、角張った岩。大小3つを寄せる。半径は約1m。</summary>
    private static ArrayMesh BuildRock(int seed)
    {
        var stone = RestCamp3D.CampStone;
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.13f, Wobble = 0.17f, Surface = SurfaceKind.Rock };
        b.Icosphere(new Vector3(0f, 0.5f, 0f), new Vector3(1f, 1.05f, 0.9f), stone, 1);
        b.Wobble = 0.1f;
        b.Icosphere(new Vector3(0.68f, 0.18f, 0.45f), new Vector3(0.48f, 0.5f, 0.42f), stone.Lightened(0.12f), 1);
        b.Icosphere(new Vector3(-0.66f, 0.1f, 0.5f), new Vector3(0.38f, 0.34f, 0.36f), stone.Darkened(0.1f), 1);
        return b.Build();
    }
}
