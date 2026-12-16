using SymmetryBreakStudio.TastyGrassShader;

namespace EscapeFromDuckovCoopMod;

// TGS submits a copy of each property block with the draw. Only lower grass in the
// nearby terrain cells for this camera, without changing the preset or rebaking it.
[HarmonyPatch(typeof(TgsManager), "OnBeginCameraRendering")]
internal static class CrawlGrass
{
    private static readonly AccessTools.FieldRef<TgsInstance, MaterialPropertyBlock> Block =
        AccessTools.FieldRefAccess<TgsInstance, MaterialPropertyBlock>("_materialPropertyBlock");
    private static readonly int Min = Shader.PropertyToID("_PositionBoundMin");
    private static readonly int Max = Shader.PropertyToID("_PositionBoundMax");
    private static readonly List<(MaterialPropertyBlock block, Vector4 min, Vector4 max)> Changed = new();
    private const float Depth = 1.05f;

    private static void Prefix(Camera renderingCamera)
    {
        if (!RescueMotion.Crawling || !TgsManager.Enable || !GameCamera.Instance ||
            renderingCamera != GameCamera.Instance.renderCamera) return;
        var eye = renderingCamera.transform.position;
        foreach (var patch in TgsInstance.AllInstances)
        {
            if (patch.Hide || patch.isGeometryDirty) continue;
            var distance = patch.tightBounds.SqrDistance(eye);
            if (distance >= 9f) continue;
            var block = Block(patch);
            if (block == null) continue;
            var min = block.GetVector(Min);
            var max = block.GetVector(Max);
            Changed.Add((block, min, max));
            Vector4 offset = Vector3.down * (Depth * Mathf.SmoothStep(1, 0, distance / 9f));
            block.SetVector(Min, min + offset);
            block.SetVector(Max, max + offset);
        }
    }

    private static void Finalizer()
    {
        foreach (var (block, min, max) in Changed)
        {
            block.SetVector(Min, min);
            block.SetVector(Max, max);
        }
        Changed.Clear();
    }
}
