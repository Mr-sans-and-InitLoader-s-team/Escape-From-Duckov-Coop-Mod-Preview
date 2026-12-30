using System;
using System.Text;
using TMPro;

namespace EscapeFromDuckovCoopMod;

[Flags]
public enum NetworkFields
{
    Upload = 1,
    Download = 2,
    Latency = 4,
    States = 8,
    Snapshots = 16,
    Default = Upload | Download | Latency
}

public partial class VersionOverlayTMP
{
    private TextMeshProUGUI _network;
    private NetManager _meter;
    private double _sampleTime;
    private long _sent, _received, _up, _down;
    private NetworkFields _fields;

    private void RefreshNetwork()
    {
        var service = NetService.Instance;
        var manager = service?.networkStarted == true ? service.netManager : null;
        var fields = CoopAISettings.ActiveGeneral.NetworkOverlay;
        if (manager == null || manager.ConnectedPeersCount == 0 || fields == 0)
        {
            _meter = null;
            if (_network && _network.enabled)
            {
                _network.enabled = false;
                _root.anchoredPosition = new Vector2(-basePadding, -basePadding);
            }
            return;
        }

        var now = Time.realtimeSinceStartupAsDouble;
        var elapsed = now - _sampleTime;
        if (_meter == manager && fields == _fields && elapsed < 1d) return;
        var sent = (long)manager.Statistics.BytesSent;
        var received = (long)manager.Statistics.BytesReceived;
        if (_meter != manager || elapsed >= 1d)
        {
            _up = _meter == manager ? (long)(Math.Max(0, sent - _sent) / elapsed) : -1;
            _down = _meter == manager ? (long)(Math.Max(0, received - _received) / elapsed) : -1;
            _meter = manager;
            _sampleTime = now;
            _sent = sent;
            _received = received;
        }

        if (!_network)
        {
            _network = CreateTMP(_canvas.transform, "NetworkReadout", baseFontSize, _label.color);
            _network.alignment = TextAlignmentOptions.TopRight;
            _network.richText = false;
            var rect = _network.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-basePadding, -basePadding);
        }
        _network.enabled = true;
        _network.color = _label.color;
        _fields = fields;
        var text = new StringBuilder();
        void Append(string value)
        {
            if (text.Length > 0) text.Append("   ");
            text.Append(value);
        }

        if ((fields & NetworkFields.Upload) != 0) Append("↑ " + Rate(_up));
        if ((fields & NetworkFields.Download) != 0) Append("↓ " + Rate(_down));
        if ((fields & NetworkFields.Latency) != 0)
        {
            int min = int.MaxValue, max = -1;
            foreach (var peer in manager.ConnectedPeerList)
            {
                if (peer.Ping < 0) continue;
                min = Math.Min(min, peer.Ping);
                max = Math.Max(max, peer.Ping);
            }
            Append(max < 0 ? "— ms" : min == max ? $"{max} ms" : $"{min}–{max} ms");
        }
        if ((fields & (NetworkFields.States | NetworkFields.Snapshots)) != 0)
        {
            var ai = AITraffic.Total();
            if ((fields & NetworkFields.States) != 0)
                Append($"AI {ai.States}/s · {Rate(ai.StateBytes)}");
            if ((fields & NetworkFields.Snapshots) != 0)
                Append($"{CoopLocalization.Get("ui.aiSettings.traffic.snapshots")} {ai.Chunks}/s · {Rate(ai.ChunkBytes)}");
        }

        _network.text = text.ToString();
        var size = _network.GetPreferredValues(_network.text);
        _network.rectTransform.sizeDelta = size;
        _root.anchoredPosition = new Vector2(-basePadding - size.x - baseFontSize * 0.72f, -basePadding);
    }

    private static string Rate(long bytes) => bytes < 0 ? "—" : PerformanceDiagnostics.FormatBytes(bytes) + "/s";
}
