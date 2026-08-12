using System.Security.Cryptography;
using System.Text.Json;

namespace P2PShare.Storage;

public sealed record CacheEntry(string Key, string FileName, long Length, string Sha256);

public sealed class CacheStore
{
    private readonly string _root;
    private readonly string _indexPath;
    private readonly Dictionary<string, CacheEntry> _index = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public CacheStore(string? root = null)
    {
        _root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".p2pshare", "cache");
        Directory.CreateDirectory(_root);
        _indexPath = Path.Combine(_root, "index.json");
        LoadIndex();
    }

    public IReadOnlyCollection<CacheEntry> Entries => _index.Values.ToArray();

    public bool Contains(string key) => _index.ContainsKey(key);

    public string GetPath(string key) => Path.Combine(_root, key);

    public async Task<CacheEntry> AddAsync(string sourcePath, CancellationToken ct = default)
    {
        var fullPath = Path.GetFullPath(sourcePath);
        await using var input = File.OpenRead(fullPath);
        var hash = await SHA256.HashDataAsync(input, ct);
        var key = Convert.ToHexString(hash).ToLowerInvariant();
        var dest = GetPath(key);

        if (!File.Exists(dest))
        {
            input.Position = 0;
            await using var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await input.CopyToAsync(output, 1024 * 1024, ct);
        }

        var entry = new CacheEntry(key, Path.GetFileName(fullPath), new FileInfo(dest).Length, key);
        await _gate.WaitAsync(ct);
        try
        {
            _index[key] = entry;
            await SaveIndexAsync(ct);
        }
        finally { _gate.Release(); }

        return entry;
    }

    public bool TryGet(string key, out CacheEntry? entry)
    {
        if (_index.TryGetValue(key, out var found) && File.Exists(GetPath(key)))
        {
            entry = found;
            return true;
        }
        entry = null;
        return false;
    }

    public async Task AddReceivedAsync(string key, string fileName, long length, Stream source, CancellationToken ct)
    {
        var dest = GetPath(key);
        var temp = dest + ".partial";
        await using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            await source.CopyToAsync(output, 1024 * 1024, ct);
        }

        var actual = await ComputeSha256Async(temp, ct);
        if (!actual.Equals(key, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(temp);
            throw new InvalidDataException("SHA-256 verification failed for received object.");
        }

        File.Move(temp, dest, true);
        await _gate.WaitAsync(ct);
        try
        {
            _index[key] = new CacheEntry(key, Path.GetFileName(fileName), length, actual);
            await SaveIndexAsync(ct);
        }
        finally { _gate.Release(); }
    }

    public static async Task<string> ComputeSha256Async(string path, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)).ToLowerInvariant();
    }

    private void LoadIndex()
    {
        if (!File.Exists(_indexPath)) return;
        try
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, CacheEntry>>(File.ReadAllText(_indexPath));
            if (data is not null)
                foreach (var pair in data) _index[pair.Key] = pair.Value;
        }
        catch { /* A corrupt index should not prevent the daemon from starting. */ }
    }

    private Task SaveIndexAsync(CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(_index, new JsonSerializerOptions { WriteIndented = true });
        return File.WriteAllTextAsync(_indexPath, json, ct);
    }
}
