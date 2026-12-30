namespace EscapeFromDuckovCoopMod;

// Vanilla fades these markers out at 10 m, but still projects the hidden entries and updates their shadows.
[HarmonyPatch(typeof(CostTakerHUD), "Awake")]
internal sealed class CostMarkerRange : MonoBehaviour
{
    private static readonly Action<CostTakerHUD, CostTaker> Show = Bind("ShowHUD");
    private static readonly Action<CostTakerHUD, CostTaker> Hide = Bind("HideHUD");
    private readonly HashSet<CostTaker> _pooled = new();
    private CostTakerHUD _hud;
    private float _nextCheck;

    private static Action<CostTakerHUD, CostTaker> Bind(string name)
    {
        var method = AccessTools.DeclaredMethod(typeof(CostTakerHUD), name, new[] { typeof(CostTaker) });
        return (Action<CostTakerHUD, CostTaker>)method?.CreateDelegate(typeof(Action<CostTakerHUD, CostTaker>));
    }

    private static void Postfix(CostTakerHUD __instance)
    {
        if (Show == null || Hide == null) return;
        var range = __instance.gameObject.AddComponent<CostMarkerRange>();
        range._hud = __instance;
        CostTaker.OnCostTakerUnregistered += range.Forget;
    }

    private void Forget(CostTaker target) => _pooled.Remove(target);
    private void OnDestroy() => CostTaker.OnCostTakerUnregistered -= Forget;

    private void Update()
    {
        if (Time.unscaledTime < _nextCheck || !_hud) return;
        _nextCheck = Time.unscaledTime + 0.15f;
        var main = CharacterMainControl.Main;
        var online = main && NetService.Instance?.networkStarted == true;
        if (!online && _pooled.Count == 0) return;
        var center = online ? main.transform.position : Vector3.zero;
        var targets = CostTaker.ActiveCostTakers;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (!target) continue;
            var distanceSq = online ? (center - target.transform.position).sqrMagnitude : 0f;
            if (distanceSq > 24f * 24f && _pooled.Add(target))
                Hide(_hud, target);
            else if (distanceSq < 18f * 18f && _pooled.Remove(target))
                Show(_hud, target);
        }
    }
}
