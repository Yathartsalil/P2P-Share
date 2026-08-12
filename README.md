# ⚡ P2P Share

**Distributed Local-Network Cache & Peer-to-Peer File Transfer**

P2P Share is a lightweight, zero-configuration LAN daemon designed to reduce redundant internet downloads when multiple computers on the same local network need the same files or build artifacts.

It uses **mDNS/DNS-SD** to discover other P2P Share nodes automatically, then transfers cached content directly between peers over the local network.

> **Current status:** MVP / proof of concept. The current implementation provides peer discovery, local content-addressed caching, and direct peer-to-peer file transfer. Transparent NuGet/Docker caching, authentication, TLS, resumable transfers, and cache eviction are planned for future versions.

---

## 🚀 Why P2P Share?

Consider a home lab or office with several machines:

```text
                 Internet
                    │
             ┌──────┴──────┐
             │             │
        Computer A     Computer B
             │             │
             └──────┬──────┘
                    │
                  LAN
```

Without a local cache, both machines may download the same large artifact from the internet.

With P2P Share:

```text
                 Internet
                    │
              Computer A
                    │
              P2P Share
                    │
                  LAN
                    │
              Computer B
                    │
              P2P Share
```

Once one machine has the content, another machine can retrieve it directly over the LAN.

This can reduce:

- redundant internet bandwidth
- download time
- repeated transfers from external servers
- build setup time across multiple machines

---

## ✨ Features

### Automatic peer discovery

P2P Share advertises itself as:

```text
_p2pshare._tcp.local.
```

Peers use mDNS/DNS-SD to discover other P2P Share nodes on the same local network.

No manual IP configuration is required for basic discovery.

### Content-addressed local cache

Cached objects are identified using **SHA-256 content hashes** rather than relying only on filenames.

Conceptually:

```text
file
  │
  ▼
SHA-256
  │
  ▼
content key
  │
  ▼
local cache
```

This makes it possible to recognize identical content even when filenames differ.

### Direct peer-to-peer transfer

When a requested object is available on another discovered peer, P2P Share can transfer it directly over the LAN.

### High-throughput streaming

The networking layer uses:

- `System.Net.Sockets`
- `System.IO.Pipelines`

for efficient streaming of large objects without loading the entire file into memory.

### Cross-platform .NET application

The project targets **.NET 8** and is designed to run on:

- Linux
- Windows
- other platforms supported by .NET 8

---

# 🧰 Tech Stack

| Component | Technology |
|---|---|
| Runtime | .NET 8 |
| Language | C# |
| Networking | `System.Net.Sockets` |
| Streaming | `System.IO.Pipelines` |
| Peer discovery | `Zeroconf` / mDNS |
| CLI | `System.CommandLine` |
| Hashing | SHA-256 |
| Storage | Local filesystem |

---

# 📁 Project Structure

```text
P2PShare/
├── Program.cs
├── P2PShare.csproj
├── README.md
├── LICENSE
│
├── Discovery/
│   ├── MdnsAdvertiser.cs
│   └── PeerDirectory.cs
│
├── Networking/
│   ├── TransferClient.cs
│   └── TransferServer.cs
│
├── Models/
│   └── Peer.cs
│
└── Storage/
    └── CacheStore.cs
```

### `Discovery/`

Handles LAN peer discovery and service advertisement.

### `Networking/`

Contains the TCP server/client responsible for peer-to-peer data transfer.

### `Storage/`

Implements local content-addressed cache storage.

### `Models/`

Contains the application's peer representation.

### `Program.cs`

Defines the command-line interface and application entry point.

---

# 💻 Requirements

You need:

- .NET 8 SDK
- a local network connection
- two or more machines on the same LAN for a real P2P test

For example:

```text
Ubuntu Laptop
       │
       │ Wi-Fi
       │
       ▼
Home Router
       ▲
       │ Wi-Fi
       │
       ▼
Windows Laptop
```

---

# 📦 Installation

## Linux / Ubuntu

Install the .NET 8 SDK:

```bash
sudo apt update
sudo apt install dotnet-sdk-8.0
```

Verify:

```bash
dotnet --version
```

You should see an `8.0.x` version.

Clone the repository or extract the project:

```bash
git clone https://github.com/Yatharthsalil/P2P-Share.git
cd ~/Downloads
unzip p2pshare-fixed.zip
cd P2PShare
```

Restore dependencies:

```bash
dotnet restore
```

Build:

```bash
dotnet build
```

A successful build looks like:

```text
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

---

## Windows

Install the **.NET 8 SDK** from:

https://dotnet.microsoft.com/download/dotnet/8.0

Open PowerShell in the extracted `P2PShare` directory:

```powershell
dotnet restore
dotnet build
```

Then start the daemon:

```powershell
dotnet run -- run
```

---

# ▶️ Running P2P Share

Start the LAN daemon:

```bash
dotnet run -- run
```

Example:

```text
P2P Share running: 192.168.1.224:49321
Service: _p2pshare._tcp.local.
Cache : /home/user/.p2pshare/cache
Press Ctrl+C to stop.
[7:39:41 PM] peers=0, objects=0
```

The daemon remains active until you press:

```text
Ctrl+C
```

---

# 🖥️ CLI

Display help:

```bash
dotnet run -- --help
```

Current commands:

```text
run                 Start the LAN daemon
peers               Discover P2P Share peers on the LAN
cache               Manage local cached objects
get <key> <output>  Download an object from a discovered peer and cache it locally
```

---

# 🔎 Discover Peers

With the daemon running on another computer on the same LAN:

```bash
dotnet run -- peers
```

Example:

```text
Found 1 peer(s):

Windows-Laptop  192.168.1.50:49321
```

If only one P2P Share instance is running on the network, it is normal to see:

```text
No peers found.
```

The application does not count itself as a remote peer.

---

# 🧪 Two-Machine Test

The best way to test the project is with two computers.

## Machine A

Start P2P Share:

```bash
dotnet run -- run
```

Example:

```text
P2P Share running: 192.168.1.224:49321
```

## Machine B

Start P2P Share:

```bash
dotnet run -- run
```

Then, in another terminal:

```bash
dotnet run -- peers
```

Machine B should discover Machine A.

The daemon's status should eventually change from:

```text
peers=0
```

to something like:

```text
peers=1
```

---

# 📂 Cache Location

By default, the local cache is stored under:

### Linux

```text
~/.p2pshare/cache
```

Example:

```text
/home/yatharth-kelkar/.p2pshare/cache
```

### Windows

```text
C:\Users\<username>\.p2pshare\cache
```

The cache contains content addressed by SHA-256 keys.

---

# 🔐 Integrity

Files are identified by SHA-256 hashes.

Conceptually:

```text
Original File
     │
     ▼
 SHA-256
     │
     ▼
Content Key
```

When content is transferred, the receiving side can use the hash to verify that the object matches the requested content.

This gives the cache a deterministic content identity instead of depending on filenames.

---

# 🌐 Network Architecture

The current MVP uses a simple architecture:

```text
┌──────────────────────────────┐
│         P2P Share Node       │
│                              │
│  ┌────────────┐              │
│  │ CLI        │              │
│  └─────┬──────┘              │
│        │                     │
│  ┌─────▼──────┐              │
│  │ Peer       │◄─── mDNS ───►│ Other Nodes
│  │ Discovery  │              │
│  └─────┬──────┘              │
│        │                     │
│  ┌─────▼──────┐              │
│  │ Transfer   │◄── TCP ─────►│
│  │ Server     │              │
│  └─────┬──────┘              │
│        │                     │
│  ┌─────▼──────┐              │
│  │ Local      │              │
│  │ Cache      │              │
│  └────────────┘              │
└──────────────────────────────┘
```

---

# 🔥 Firewall / Network Notes

P2P Share exposes its TCP transfer service on the port displayed when the daemon starts.

Example:

```text
192.168.1.224:49321
```

If peer discovery works but transfers fail, check the host firewall and make sure the required TCP port is reachable from the LAN.

On Ubuntu, inspect UFW with:

```bash
sudo ufw status
```

Do **not** disable your firewall globally just to test the application. Prefer adding a narrowly scoped LAN rule for the P2P Share port.

On Windows, Windows Defender Firewall may also require an inbound rule for the P2P Share TCP port.

---

# 🛠️ Development

Build:

```bash
dotnet build
```

Run:

```bash
dotnet run -- run
```

Restore dependencies:

```bash
dotnet restore
```

Run the CLI help:

```bash
dotnet run -- --help
```

---

# 📈 Future Roadmap

The MVP establishes the core LAN discovery, cache, and peer-transfer foundation.

Planned improvements include:

- [ ] Automatic peer selection
- [ ] Resumable large-file transfers
- [ ] Transfer progress indicators
- [ ] Concurrent transfers
- [ ] Cache size limits
- [ ] LRU / TTL cache eviction
- [ ] Authentication between peers
- [ ] TLS-encrypted transfers
- [ ] Access-control policies
- [ ] Bandwidth throttling
- [ ] Better peer health checks
- [ ] Automatic replication
- [ ] Transparent NuGet package caching
- [ ] Docker layer caching
- [ ] Build artifact caching
- [ ] Background service / systemd integration
- [ ] Windows service support
- [ ] Container image deployment
- [ ] Web dashboard
- [ ] Metrics and observability

---

# 🎯 Long-Term Goal

The larger vision is to turn P2P Share into a **local distributed cache for home labs, development teams, and small office networks**.

For example:

```text
                 Internet
                    │
                    ▼
             ┌──────────────┐
             │ First machine│
             └──────┬───────┘
                    │
                 LAN cache
        ┌───────────┼───────────┐
        ▼           ▼           ▼
   Developer A  Developer B  CI Runner
```

Instead of repeatedly downloading the same artifacts externally, machines can reuse data already available inside the local network.

The eventual goal is for developers to use P2P Share without needing to think about it: the system discovers peers, locates cached content, and retrieves it locally whenever possible.

---

# ⚠️ Current Limitations

This is an **MVP**, not a production-ready distributed cache.

The current implementation does not yet provide:

- encryption
- peer authentication
- resumable transfers
- sophisticated cache eviction
- automatic failover
- Docker registry integration
- NuGet proxy integration
- strong access control
- production-grade monitoring

Do not expose the daemon directly to the public internet.

Use it on a trusted LAN while developing and testing.

---

# 🤝 Contributing

Contributions are welcome.

Typical areas for contribution include:

- networking improvements
- cache algorithms
- cross-platform support
- Docker integration
- NuGet integration
- security hardening
- testing
- performance optimization
- documentation

A typical development workflow:

```bash
git clone https://github.com/Yatharthsalil/P2P-Share.git
cd P2PShare
dotnet restore
dotnet build
dotnet run -- --help
```

---

# 📄 License

MIT License.

See [`LICENSE`](LICENSE) for the full license text.
