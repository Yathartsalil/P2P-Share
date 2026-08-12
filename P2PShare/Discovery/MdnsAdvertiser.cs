using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace P2PShare.Discovery;

// Minimal DNS-SD advertiser. Zeroconf is used by peers for resolving this service;
// this class supplies the corresponding local announcements without another runtime dependency.
public sealed class MdnsAdvertiser : IDisposable
{
    public const string ServiceType = "_p2pshare._tcp.local.";
    private const string MulticastAddress = "224.0.0.251";
    private const int MdnsPort = 5353;

    private readonly UdpClient _udp = new(AddressFamily.InterNetwork);
    private readonly string _instance;
    private readonly string _hostName;
    private readonly int _port;
    private readonly IPAddress _localAddress;
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public MdnsAdvertiser(string instance, int port)
    {
        _instance = Sanitize(instance);
        _hostName = $"{Sanitize(Environment.MachineName)}.local.";
        _port = port;
        _localAddress = GetLanAddress();

        _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        _udp.Client.Bind(new IPEndPoint(IPAddress.Any, MdnsPort));
        _udp.JoinMulticastGroup(IPAddress.Parse(MulticastAddress));
    }

    public string LocalAddress => _localAddress.ToString();

    public Task StartAsync()
    {
        _loop ??= Task.Run(LoopAsync);
        return Task.CompletedTask;
    }

    private async Task LoopAsync()
    {
        await AnnounceAsync();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        try
        {
            while (await timer.WaitForNextTickAsync(_cts.Token))
                await AnnounceAsync();
        }
        catch (OperationCanceledException) { }
    }

    private async Task AnnounceAsync()
    {
        var packet = BuildResponse();
        await _udp.SendAsync(packet, packet.Length, new IPEndPoint(IPAddress.Parse(MulticastAddress), MdnsPort));
    }

    private byte[] BuildResponse()
    {
        using var ms = new MemoryStream();
        WriteU16(ms, 0);              // ID
        WriteU16(ms, 0x8400);         // authoritative response
        WriteU16(ms, 0);              // questions
        WriteU16(ms, 4);              // answers
        WriteU16(ms, 0); WriteU16(ms, 0);

        var instance = $"{_instance}.{ServiceType}";
        var host = _hostName;

        WriteName(ms, ServiceType); WriteU16(ms, 12); WriteU16(ms, 1); WriteU32(ms, 120); WriteU16(ms, (ushort)(NameLength(instance))); WriteName(ms, instance);
        WriteName(ms, instance); WriteU16(ms, 33); WriteU16(ms, 1); WriteU32(ms, 120); WriteU16(ms, (ushort)(6 + NameLength(host)));
        WriteU16(ms, 0); WriteU16(ms, 0); WriteU16(ms, (ushort)_port); WriteName(ms, host);

        var txt = BuildTxtRecord(
            "version=1",
            "node=" + _instance,
            "protocol=1");
        WriteName(ms, instance); WriteU16(ms, 16); WriteU16(ms, 1); WriteU32(ms, 120); WriteU16(ms, (ushort)txt.Length); ms.Write(txt);

        WriteName(ms, host); WriteU16(ms, 1); WriteU16(ms, 1); WriteU32(ms, 120); WriteU16(ms, 4); ms.Write(_localAddress.GetAddressBytes());
        return ms.ToArray();
    }

    private static byte[] BuildTxtRecord(params string[] entries)
    {
        using var ms = new MemoryStream();
        foreach (var entry in entries)
        {
            var bytes = Encoding.UTF8.GetBytes(entry);
            if (bytes.Length > 255) throw new ArgumentException("mDNS TXT entry is too long.");
            ms.WriteByte((byte)bytes.Length);
            ms.Write(bytes);
        }
        return ms.ToArray();
    }

    private static int NameLength(string name)
    {
        var bytes = 1 + Encoding.UTF8.GetBytes(name).Length + 1;
        return bytes;
    }

    private static void WriteName(Stream s, string name)
    {
        foreach (var label in name.TrimEnd('.').Split('.'))
        {
            var bytes = Encoding.UTF8.GetBytes(label);
            s.WriteByte((byte)bytes.Length);
            s.Write(bytes, 0, bytes.Length);
        }
        s.WriteByte(0);
    }

    private static void WriteU16(Stream s, ushort value)
    {
        Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteUInt16BigEndian(b, value); s.Write(b);
    }
    private static void WriteU32(Stream s, uint value)
    {
        Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, value); s.Write(b);
    }

    private static string Sanitize(string value) => new(value.Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());

    private static IPAddress GetLanAddress()
    {
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up))
        {
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            foreach (var ua in ni.GetIPProperties().UnicastAddresses)
            {
                if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                    return ua.Address;
            }
        }
        return IPAddress.Loopback;
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { }
        _udp.Dispose();
        _cts.Dispose();
    }
}
