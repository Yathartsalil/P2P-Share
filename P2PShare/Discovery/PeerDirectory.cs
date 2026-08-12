using P2PShare.Models;
using Zeroconf;

namespace P2PShare.Discovery;

public sealed class PeerDirectory
{
    private readonly string _selfId;
    private readonly int _selfPort;
    private readonly Dictionary<string, Peer> _peers = new(StringComparer.OrdinalIgnoreCase);

    public PeerDirectory(string selfId, int selfPort) { _selfId = selfId; _selfPort = selfPort; }

    public IReadOnlyCollection<Peer> Snapshot() => _peers.Values.OrderBy(p => p.Name).ToArray();

    public async Task<IReadOnlyCollection<Peer>> RefreshAsync(CancellationToken ct = default)
    {
        var results = await ZeroconfResolver.ResolveAsync(MdnsAdvertiser.ServiceType, TimeSpan.FromSeconds(1), cancellationToken: ct);
        foreach (var host in results)
        {
            var address = host.IPAddresses.FirstOrDefault(ip => ip.Contains('.'));
            if (address is null) continue;

            foreach (var service in host.Services.Values)
            {
                var port = service.Port;
                var name = service.ServiceName ?? host.DisplayName;
                var id = name;
                if (id == _selfId && port == _selfPort) continue;
                _peers[id] = new Peer(id, name, address, port, DateTimeOffset.UtcNow);
            }
        }
        return Snapshot();
    }
}
