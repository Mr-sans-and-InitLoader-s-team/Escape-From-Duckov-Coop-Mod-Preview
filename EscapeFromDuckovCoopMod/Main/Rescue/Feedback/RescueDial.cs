using UnityEngine.UI;

namespace EscapeFromDuckovCoopMod;

internal sealed class RescueDial : Graphic
{
    internal static readonly Color Amber = new Color32(255, 201, 92, 255);
    internal static readonly Color Critical = new Color32(255, 116, 94, 255);
    private static readonly Color Backing = new Color32(31, 24, 22, 230);
    private static readonly Vector2[] Trace =
    {
        new(-21, 0), new(-7, 0), new(-4, 9), new(1, -10), new(5, 3), new(8, 0), new(21, 0)
    };

    private float _fill = 1;
    private float _pulse = 1;

    internal void SetTime(float seconds, bool expired)
    {
        if (expired && _fill == 0 && _pulse == 1 && color == Critical) return;
        _fill = expired ? 0 : Mathf.Clamp01(seconds / RescueSession.Seconds);
        color = expired ? Critical : Color.Lerp(Critical, Amber, Mathf.InverseLerp(2, 12, seconds));
        var phase = Mathf.Repeat(RescueSession.Seconds - seconds, seconds <= 3 ? .5f : 1);
        _pulse = expired ? 1 : 1 + .15f * Beat(phase) + .08f * Beat(phase - .2f);
        SetVerticesDirty();
    }

    private static float Beat(float time) => Mathf.SmoothStep(1, 0, Mathf.Abs(time - .1f) * 10);

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var unit = rectTransform.rect.width / 100f;
        var halo = color;
        halo.a = .4f;
        Arc(mesh, 40 * unit, 50 * unit, halo, new Color(halo.r, halo.g, halo.b, 0), 1);
        Arc(mesh, 0, 40 * unit, Backing, Backing, 1);
        Arc(mesh, 33 * unit, 40 * unit, halo, halo, 1);
        Arc(mesh, 33 * unit, 40 * unit, color, color, _fill);

        unit *= _pulse;
        Stroke(mesh, Vector2.left * 21, Vector2.right * 21, 7.5f, unit, color);
        Stroke(mesh, Vector2.down * 21, Vector2.up * 21, 7.5f, unit, color);
        for (var i = 1; i < Trace.Length; i++)
            Stroke(mesh, Trace[i - 1], Trace[i], 1.4f, unit, Backing);
    }

    private static void Stroke(VertexHelper mesh, Vector2 from, Vector2 to, float radius, float unit, Color tint)
    {
        var side = Vector2.Perpendicular(to - from).normalized * radius;
        var first = mesh.currentVertCount;
        mesh.AddVert((from - side) * unit, tint, Vector2.zero);
        mesh.AddVert((from + side) * unit, tint, Vector2.zero);
        mesh.AddVert((to + side) * unit, tint, Vector2.zero);
        mesh.AddVert((to - side) * unit, tint, Vector2.zero);
        mesh.AddTriangle(first, first + 1, first + 2);
        mesh.AddTriangle(first, first + 2, first + 3);
    }

    private static void Arc(VertexHelper mesh, float inner, float outer, Color inside, Color outside, float fraction)
    {
        var count = Mathf.CeilToInt(fraction * 80);
        for (var i = 0; i <= count && count > 0; i++)
        {
            var angle = Mathf.PI * 2 * fraction * i / count;
            var direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            var index = mesh.currentVertCount;
            mesh.AddVert(direction * inner, inside, Vector2.zero);
            mesh.AddVert(direction * outer, outside, Vector2.zero);
            if (i == 0) continue;
            mesh.AddTriangle(index - 2, index - 1, index);
            mesh.AddTriangle(index, index - 1, index + 1);
        }
    }
}
