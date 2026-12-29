namespace EscapeFromDuckovCoopMod;

internal static class AdaptiveDetail
{
    // Zero keeps the configured range. Never change spawn or despawn distances.
    internal static float Radius { get; private set; }
    private static float _elapsed;
    private static int _frames;
    private static int _streak;

    internal static void Reset()
    {
        Radius = _elapsed = 0f;
        _frames = _streak = 0;
    }

    internal static void Sample(float delta)
    {
        if (!(delta > 0f) || delta > .25f) return;
        _elapsed += delta;
        _frames++;
        if (_elapsed < 1f) return;
        var fps = _frames / _elapsed;
        _elapsed = 0f;
        _frames = 0;

        // Require sustained pressure and a separate recovery threshold.
        var next = fps < 40f || Radius == 36f && fps < 46f ? 36f :
            fps < 55f || Radius > 0f && fps < 58f ? 60f : 0f;
        if (next == Radius) _streak = 0;
        else
        {
            var reducing = Radius == 0f || next == 36f;
            _streak = reducing ? Mathf.Max(0, _streak) + 1 : Mathf.Min(0, _streak) - 1;
            if (_streak < 2 && _streak > -3) return;
            Radius = next;
            _streak = 0;
        }
    }
}
