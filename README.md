# LuxProtocol

The protocol between LuxDSP, the server of [Lux High Precision Audio](https://luxhpa.github.io), and its players, with its .NET
library `LuxHPA.Protocol`. LuxDSP, LuxPlayer and LuxDroid build on it, so the server and every player speak the
same contract.

To download, install and use Lux, see [luxhpa.github.io](https://luxhpa.github.io). The protocol is specified in
[docs/PROTOCOL.md](docs/PROTOCOL.md).

## Build

The library stands alone and needs the .NET 10 SDK. LuxDSP, LuxPlayer and LuxDroid reference it by relative path,
from a clone next to theirs.

```sh
git clone https://github.com/LuxHPA/luxprotocol.git
dotnet build luxprotocol/LuxProtocol.slnx -c Release
dotnet test luxprotocol/LuxProtocol.slnx
```

## License

GPL-3.0-or-later, see [LICENSE](LICENSE).
