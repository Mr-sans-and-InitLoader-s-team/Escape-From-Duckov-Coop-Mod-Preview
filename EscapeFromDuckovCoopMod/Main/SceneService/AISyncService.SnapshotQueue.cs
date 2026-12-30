namespace EscapeFromDuckovCoopMod;

public sealed partial class AISyncService
{
    // Pace reliable chunks by their serialized size and leave room for gameplay.
    private float SnapshotBytesPerSecond => Service.playerStatuses.Count > 1 ? 24 * 1024f : 48 * 1024f;
    private readonly Dictionary<NetPeer, float> _nextChunkSend = new();
    private readonly Dictionary<NetPeer, Queue<(int[] Ids, bool Reset)>> _serverSnapshotChunks = new();

    private IEnumerable<AISyncEntry> Server_SnapshotEntries(bool vehiclesOnly = false) => CoopSyncDatabase.AI.Entries
        .Where(entry => !vehiclesOnly || entry != null && entry.IsVehicle)
        .OrderByDescending(entry => entry != null && HasNativeArea(entry.CharacterPresetKey));

    private void SendSnapshotChunk(NetPeer peer, List<int> ids, bool reset)
    {
        if (!IsServer || peer == null || ids == null || ids.Count == 0) return;
        if (!_serverSnapshotChunks.TryGetValue(peer, out var chunks))
            _serverSnapshotChunks[peer] = chunks = new();
        chunks.Enqueue((ids.ToArray(), reset));
    }

    private void Server_FlushSnapshotChunks()
    {
        foreach (var peer in _serverSnapshotChunks.Keys.ToArray())
        {
            if (peer.ConnectionState != ConnectionState.Connected)
            {
                _serverSnapshotChunks.Remove(peer);
                _nextChunkSend.Remove(peer);
                continue;
            }
            // Leave capacity for interactions while a large AI snapshot is still being delivered.
            var queued = Service.netManager.GetReliableQueueLength(peer);
            if (queued >= ReliableBacklog) continue;
            var chunks = _serverSnapshotChunks[peer];
            if (chunks.Count == 0)
            {
                if (queued <= 0) _serverSnapshotChunks.Remove(peer);
                continue;
            }
            if (_nextChunkSend.TryGetValue(peer, out var due) && Time.unscaledTime < due) continue;
            var chunk = chunks.Dequeue();
            var entries = new List<AISnapshotEntry>(chunk.Ids.Length);
            foreach (var id in chunk.Ids)
                if (CoopSyncDatabase.AI.TryGet(id, out var entry)) entries.Add(BuildSnapshotEntry(entry));
            // Health, buffs and pose may have changed while this peer was congested.
            Server_SendSnapshotChunk(peer, entries, chunk.Reset);
        }
    }
}
