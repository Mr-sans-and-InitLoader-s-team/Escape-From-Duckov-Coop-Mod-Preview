namespace EscapeFromDuckovCoopMod;

internal static class BunkerVisibility
{
    // A host change lasts until the next local choice and never overwrites personal settings.
    private static bool? _roomValue;
    internal static bool Hidden => _roomValue ?? CoopAISettings.ActiveGeneral.HideGuestsInBunker;

    internal static void SendTo(NetPeer peer)
    {
        var message = new BunkerVisibilityRpc { Hidden = Hidden };
        CoopTool.SendRpcTo(peer, in message);
    }

    internal static void Receive(RpcContext context, BunkerVisibilityRpc message)
    {
        if (context.IsServer || !context.Service.networkStarted) return;
        _roomValue = message.Hidden;
        AISyncSettingsUI.Instance?.RefreshBunkerVisibility();
    }

    internal static void SetLocal(bool hidden)
    {
        _roomValue = null;
        var service = NetService.Instance;
        if (service?.networkStarted != true || !service.IsServer || Hidden == hidden) return;
        var message = new BunkerVisibilityRpc { Hidden = hidden };
        CoopTool.SendRpc(in message);
    }

    internal static void Reset()
    {
        _roomValue = null;
        AISyncSettingsUI.Instance?.RefreshBunkerVisibility();
    }
}
