using System.CommandLine;
using P2PShare.Discovery;
using P2PShare.Models;
using P2PShare.Networking;
using P2PShare.Storage;

const int DefaultPort = 49321;
var store = new CacheStore();

var root = new RootCommand("P2P Share — distributed LAN cache and peer-to-peer file transfer");

var runPortOption = new Option<int>("--port")
{
    Description = "TCP port (use 0 for an ephemeral port)",
    DefaultValueFactory = _ => DefaultPort
};

var run = new Command("run", "Start the LAN daemon");
run.Options.Add(runPortOption);
run.SetAction(async parseResult =>
{
    var port = parseResult.GetValue(runPortOption);
    var nodeId = Environment.MachineName + "-" + Environment.ProcessId;

    await using var server = new TransferServer(port, store);
    _ = server.StartAsync();

    using var advertiser = new MdnsAdvertiser(nodeId, server.Port);
    await advertiser.StartAsync();

    var directory = new PeerDirectory(nodeId, server.Port);

    Console.WriteLine($"P2P Share running: {advertiser.LocalAddress}:{server.Port}");
    Console.WriteLine("Service: _p2pshare._tcp.local.");
    Console.WriteLine("Cache : " + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".p2pshare", "cache"));
    Console.WriteLine("Press Ctrl+C to stop.");

    using var stop = new ManualResetEventSlim(false);
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Set(); };

    while (!stop.IsSet)
    {
        try
        {
            await directory.RefreshAsync();
            var peers = directory.Snapshot();
            Console.WriteLine($"[{DateTime.Now:T}] peers={peers.Count}, objects={store.Entries.Count}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"discovery error: {ex.Message}");
        }

        await Task.Delay(TimeSpan.FromSeconds(10));
    }
});
root.Subcommands.Add(run);

var peersCmd = new Command("peers", "Discover P2P Share peers on the LAN");
peersCmd.SetAction(async _ =>
{
    var probeId = "probe-" + Environment.ProcessId;
    using var temp = new MdnsAdvertiser(probeId, DefaultPort);
    await temp.StartAsync();

    var directory = new PeerDirectory(probeId, DefaultPort);
    var peers = await directory.RefreshAsync();

    if (peers.Count == 0)
        Console.WriteLine("No peers found.");
    else
        foreach (var peer in peers)
            Console.WriteLine(peer);
});
root.Subcommands.Add(peersCmd);

var cache = new Command("cache", "Manage local cached objects");

var fileArgument = new Argument<FileInfo>("file")
{
    Description = "File to add to the local cache"
};

var add = new Command("add", "Add a file to the local content-addressed cache");
add.Arguments.Add(fileArgument);
add.SetAction(async parseResult =>
{
    var file = parseResult.GetValue(fileArgument);
    var entry = await store.AddAsync(file!.FullName);
    Console.WriteLine($"key    {entry.Key}");
    Console.WriteLine($"name   {entry.FileName}");
    Console.WriteLine($"size   {entry.Length:N0} bytes");
});
cache.Subcommands.Add(add);

var list = new Command("list", "List cached objects");
list.SetAction(_ =>
{
    foreach (var entry in store.Entries.OrderByDescending(x => x.Length))
        Console.WriteLine($"{entry.Key}  {entry.Length,12:N0}  {entry.FileName}");
});
cache.Subcommands.Add(list);
root.Subcommands.Add(cache);

var keyArgument = new Argument<string>("key")
{
    Description = "SHA-256 content key"
};
var outputArgument = new Argument<DirectoryInfo>("output")
{
    Description = "Directory where the materialized file should be written"
};
var peerOption = new Option<string?>("--peer")
{
    Description = "Peer address in host:port form; otherwise discover peers"
};

var get = new Command("get", "Download an object from a discovered peer and cache it locally");
get.Arguments.Add(keyArgument);
get.Arguments.Add(outputArgument);
get.Options.Add(peerOption);
get.SetAction(async parseResult =>
{
    var key = parseResult.GetValue(keyArgument)!;
    var output = parseResult.GetValue(outputArgument)!;
    var peerArg = parseResult.GetValue(peerOption);

    if (store.TryGet(key, out var local) && local is not null)
    {
        await MaterializeAsync(store.GetPath(key), output.FullName, local.FileName);
        Console.WriteLine($"cache hit: {local.FileName}");
        return;
    }

    var probeId = "probe-" + Environment.ProcessId;
    using var probe = new MdnsAdvertiser(probeId, DefaultPort);
    await probe.StartAsync();
    var directory = new PeerDirectory(probeId, DefaultPort);
    var peers = await directory.RefreshAsync();

    if (!string.IsNullOrWhiteSpace(peerArg))
    {
        var split = peerArg.Split(':', 2);
        if (split.Length != 2 || !int.TryParse(split[1], out var p))
            throw new ArgumentException("--peer must be host:port");

        peers = new[]
        {
            new Peer("manual", "manual", split[0], p, DateTimeOffset.UtcNow)
        };
    }

    var client = new TransferClient();
    Exception? last = null;

    foreach (var peer in peers)
    {
        try
        {
            Console.WriteLine($"trying {peer.Address}:{peer.Port} ...");
            var entry = await client.DownloadAsync(peer, key, store);
            await MaterializeAsync(store.GetPath(key), output.FullName, entry.FileName);
            Console.WriteLine($"downloaded {entry.FileName} from {peer.Address}");
            return;
        }
        catch (Exception ex)
        {
            last = ex;
        }
    }

    throw new FileNotFoundException($"Object {key} was not found on discovered peers.", last);
});
root.Subcommands.Add(get);

return root.Parse(args).Invoke();

static async Task MaterializeAsync(string cachedPath, string outputDirectory, string fileName)
{
    Directory.CreateDirectory(outputDirectory);
    var target = Path.Combine(outputDirectory, Path.GetFileName(fileName));
    await using var source = File.OpenRead(cachedPath);
    await using var dest = File.Create(target);
    await source.CopyToAsync(dest);
    Console.WriteLine($"saved {target}");
}
