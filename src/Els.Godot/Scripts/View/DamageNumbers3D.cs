using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>ダメージ数値の見た目の種類。</summary>
public enum DamageNumberKind : byte
{
    /// <summary>敵への通常のダメージ。</summary>
    Normal,

    /// <summary>敵への、スキルか大きなダメージ。</summary>
    Heavy,

    /// <summary>スーパーアーマーで耐えた敵へのダメージ。</summary>
    Armored,

    /// <summary>自分や仲間が受けたダメージ。</summary>
    Taken,
}

/// <summary>当たった場所から浮き上がって消えるダメージ数値。ラベルを使い回すので、多段ヒットでもノードは増えない。</summary>
public partial class DamageNumbers3D : Node3D
{
    private const int Capacity = 48;
    private const float Duration = 0.85f;

    /// <summary>出た瞬間の拡大が収まるまでの秒数。</summary>
    private const float PopDuration = 0.12f;

    /// <summary>寿命のうち、消え始める時点の割合。</summary>
    private const float FadeStart = 0.55f;
    private const float RiseSpeed = 2.4f;
    private const float Gravity = 2.8f;
    private const float PixelSize = 0.0052f;

    /// <summary>これ以上のダメージは、通常攻撃でも大きく金色で出す。</summary>
    private const int HeavyDamage = 60;

    private static readonly Color OutlineColor = new("1a1420");
    private static readonly Color TakenOutlineColor = new("3a0008");

    private readonly Popup[] _popups = new Popup[Capacity];
    private int _next;

    public override void _Ready()
    {
        for (var i = 0; i < Capacity; i++)
        {
            var label = new Label3D
            {
                Name = $"Damage{i}",
                FontSize = 72,
                OutlineSize = 22,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                RenderPriority = 5,
                OutlineRenderPriority = 4,
                Visible = false,
            };
            AddChild(label);
            _popups[i].Label = label;
        }
    }

    public override void _Process(double delta)
    {
        for (var i = 0; i < Capacity; i++)
        {
            ref var popup = ref _popups[i];
            if (popup.Active)
            {
                popup.Age += (float)delta;
                Apply(ref popup);
            }
        }
    }

    public static DamageNumberKind GetKind(int damage, bool isAlly, bool isArmored, bool isSkill) =>
        isAlly ? DamageNumberKind.Taken
        : isArmored ? DamageNumberKind.Armored
        : isSkill || damage >= HeavyDamage ? DamageNumberKind.Heavy
        : DamageNumberKind.Normal;

    /// <param name="contact">攻撃の当たった範囲。</param>
    /// <param name="headY">当てられたファイターの頭の高さ。数値はこれより大きく上には出さない。</param>
    public void Spawn(Stage3D stage, in CombatBox contact, float headY, byte depthLane, int damage, DamageNumberKind kind)
    {
        if (damage <= 0)
        {
            return;
        }

        var frame = stage.SampleFrame(contact.CenterS, depthLane);
        var y = Mathf.Min(contact.CenterY + 0.55f, headY + 0.2f);

        // 同時に出た数値が重ならないよう、左右は交互、高さは3段に振り分けてから散らす。
        var side = (_next % 2 == 0 ? 1f : -1f) * (float)GD.RandRange(0.08, 0.42);
        ref var popup = ref _popups[_next];
        popup.Origin = frame.Position
            + (frame.Tangent * side)
            + (Vector3.Up * (y + (_next % 3 * 0.3f) + (float)GD.RandRange(-0.06, 0.06)))
            + (frame.Lateral * 0.45f);
        _next = (_next + 1) % Capacity;
        popup.Drift = frame.Tangent * (side * 1.4f);
        popup.Age = 0f;
        popup.Active = true;
        popup.Color = kind switch
        {
            DamageNumberKind.Heavy => new Color("ffc21f"),
            DamageNumberKind.Armored => new Color("6ee8ff"),
            DamageNumberKind.Taken => new Color("ff4a4a"),
            _ => new Color("fff6c4"),
        };
        popup.Outline = kind == DamageNumberKind.Taken ? TakenOutlineColor : OutlineColor;

        var label = popup.Label;
        label.Text = damage.ToString(System.Globalization.CultureInfo.InvariantCulture);
        label.PixelSize = PixelSize * (kind == DamageNumberKind.Heavy ? 1.35f : 1f);
        ViewParts.FitFocus(label);
        Apply(ref popup);
    }

    public void Clear()
    {
        for (var i = 0; i < Capacity; i++)
        {
            _popups[i].Active = false;
            _popups[i].Label.Visible = false;
        }
    }

    private static void Apply(ref Popup popup)
    {
        var label = popup.Label;
        var t = popup.Age / Duration;
        popup.Active = t < 1f;
        label.Visible = popup.Active;
        if (!popup.Active)
        {
            return;
        }

        // 勢いよく浮き、頂点の近くでゆっくりになりながら消える。
        var age = popup.Age;
        label.Position = popup.Origin + (popup.Drift * age) + (Vector3.Up * ((RiseSpeed * age) - (0.5f * Gravity * age * age)));
        label.Scale = Vector3.One * Mathf.Lerp(1.5f, 1f, Mathf.Min(age / PopDuration, 1f));
        var alpha = 1f - Mathf.SmoothStep(FadeStart, 1f, t);
        label.Modulate = popup.Color with { A = alpha };
        label.OutlineModulate = popup.Outline with { A = alpha };
    }

    private struct Popup
    {
        public Label3D Label;
        public bool Active;
        public float Age;
        public Vector3 Origin;
        public Vector3 Drift;
        public Color Color;
        public Color Outline;
    }
}
