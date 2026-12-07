namespace EscapeFromDuckovCoopMod;

internal sealed class AIActivationOrder
{
    private long _received;
    private readonly Dictionary<int, (long Order, bool Activated)> _latest = new();

    internal long Receive() => ++_received;

    internal bool Apply(int id, long order, bool activated)
    {
        if (_latest.TryGetValue(id, out var previous) && (order <= 0 || order <= previous.Order))
            return previous.Activated;
        if (order > 0) _latest[id] = (order, activated);
        return activated;
    }

    internal void Clear()
    {
        _latest.Clear();
        _received = 0;
    }
}
