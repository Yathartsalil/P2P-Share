namespace P2PShare.Models;

public sealed record Peer(string Id, string Name, string Address, int Port, DateTimeOffset LastSeen)
{
    public override string ToString() => $"{Name,-24} {Address}:{Port}  ({Id})";
}
