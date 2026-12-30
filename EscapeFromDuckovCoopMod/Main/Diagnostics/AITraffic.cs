using System.Text;
using System.Text.RegularExpressions;

namespace EscapeFromDuckovCoopMod;

// Each connection owns its counters. Bytes include the RPC opcode, not transport headers.
internal struct AITraffic
{
    private int _second;
    private (int States, int StateBytes, int Chunks, int ChunkBytes) _current, _previous;

    internal static void RecordState(NetPeer peer, int bytes, int count = 1) => Record(peer, bytes, false, count);
    internal static void RecordSnapshot(NetPeer peer, int bytes) => Record(peer, bytes, true);

    private static void Record(NetPeer peer, int bytes, bool snapshot, int count = 1)
    {
        var service = NetService.Instance;
        if (service is null || peer == null || !service.playerStatuses.TryGetValue(peer, out var player) || player == null) return;

        ref var meter = ref player.AiTraffic;
        meter.Advance((int)Time.unscaledTime);
        if (snapshot)
        {
            meter._current.Chunks++;
            meter._current.ChunkBytes += bytes;
        }
        else
        {
            meter._current.States += count;
            meter._current.StateBytes += bytes;
        }
    }

    private void Advance(int second)
    {
        if (_second == second) return;
        _previous = second == _second + 1 ? _current : default;
        _current = default;
        _second = second;
    }

    internal static (int States, int StateBytes, int Chunks, int ChunkBytes) Total()
    {
        var service = NetService.Instance;
        var second = (int)Time.unscaledTime;
        (int States, int StateBytes, int Chunks, int ChunkBytes) total = default;
        foreach (var pair in service.playerStatuses)
        {
            if (pair.Value == null || pair.Key.ConnectionState != ConnectionState.Connected ||
                !service.IsServer && pair.Key != service.connectedPeer) continue;
            ref var meter = ref pair.Value.AiTraffic;
            meter.Advance(second);
            total.States += meter._previous.States;
            total.StateBytes += meter._previous.StateBytes;
            total.Chunks += meter._previous.Chunks;
            total.ChunkBytes += meter._previous.ChunkBytes;
        }
        return total;
    }

    internal static string FormatRates()
    {
        var service = NetService.Instance;
        if (!service || !service.networkStarted || service.playerStatuses.Count == 0) return string.Empty;

        var second = (int)Time.unscaledTime;
        var rows = new StringBuilder();
        foreach (var pair in service.playerStatuses)
        {
            var peer = pair.Key;
            var player = pair.Value;
            if (player == null || peer.ConnectionState != ConnectionState.Connected) continue;
            if (!service.IsServer && peer != service.connectedPeer) continue;

            player.AiTraffic.Advance(second);
            var rate = player.AiTraffic._previous;
            var label = service.IsServer ? GuestName(player, peer.Id) : CoopLocalization.Get("ui.playerStatus.local");
            if (rows.Length > 0) rows.Append('\n');
            rows.Append(CoopLocalization.Get("ui.aiSettings.traffic.row", label, rate.States, rate.StateBytes, rate.Chunks, rate.ChunkBytes));
        }
        return rows.ToString();
    }

    private static string GuestName(PlayerStatus player, int id)
    {
        var name = player.PlayerName;
        if (string.IsNullOrWhiteSpace(name) || name == player.EndPoint ||
            Regex.IsMatch(name, @"[\p{Cc}\p{Cf}\p{Zl}\p{Zp}<>:]|(?:\d{1,3}\.){3}\d{1,3}"))
            name = CoopLocalization.Get("ui.room.member");
        else if (name.Length > 12)
            name = name.Substring(0, char.IsHighSurrogate(name[11]) ? 11 : 12) + "…";
        return $"#{id} {name}";
    }
}
