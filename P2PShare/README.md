# P2P Share ⚡

A zero-configuration local-network cache and peer-to-peer file transfer daemon for home labs, development machines, and small office networks.

## What it does

- Announces `_p2pshare._tcp.local.` over mDNS/DNS-SD.
- Discovers peers using the `Zeroconf` .NET package.
- Stores files in a content-addressed cache using SHA-256 keys.
- Transfers large files directly over TCP without routing through a central server.
- Uses `System.IO.Pipelines` in the transfer path for buffered high-throughput streaming.
- Provides a small CLI through `System.CommandLine`.

`Zeroconf` 3.7.16 supports .NET 8, and `System.CommandLine` 2.0.10 targets .NET 8 and higher. citeturn662140search6turn662140search1

## Build

Install the .NET 8 SDK, then:

```bash
dotnet restore
dotnet build -c Release
```

## Run on machine A

```bash
dotnet run -- run
```

Add a file to its cache:

```bash
dotnet run -- cache add ./ubuntu.iso
```

The command prints a SHA-256 key such as:

```text
key    2c26b46b68ffc68ff99b453c1d30413413422f1643e8a2f33c4dbf0...
```

## Run on machine B

Start the daemon:

```bash
dotnet run -- run
```

Check discovery:

```bash
dotnet run -- peers
```

Fetch the object by content hash:

```bash
dotnet run -- get <sha256-key> ./downloads
```

P2P Share checks the local cache first. On a miss it discovers peers over mDNS, tries them directly, verifies the received object's SHA-256, stores it locally, and materializes a copy in the requested output directory.

## Why this is useful

The content-addressed design means identical objects only need to enter your LAN once. This is a natural foundation for sharing build artifacts, package caches, Docker layers, ISO images, VM images, and other large immutable blobs between lab nodes.

## Security notes

This MVP assumes a trusted LAN. Traffic is not encrypted and there is no authentication or authorization layer yet. Do not expose the TCP listener outside your private network.

## Next upgrades

1. TLS with per-node certificates and mutual authentication.
2. Resumable/ranged transfers for interrupted large files.
3. Automatic cache lookup for NuGet and OCI/Docker content.
4. LRU/size-based eviction policies.
5. Peer health scoring and parallel chunk downloads.
6. A small REST API and web dashboard.
7. systemd + Windows Service installers.
8. Content manifests and Merkle-tree verification for multi-chunk objects.
