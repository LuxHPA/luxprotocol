# LuxProtocol

The protocol between LuxDSP, the server of [Lux High Precision Audio](https://luxhpa.github.io), and its players, and
`LuxHPA.Protocol`, the .NET library that implements it. LuxDSP, LuxPlayer and LuxDroid all use this library.

For downloads and the user guide, see [luxhpa.github.io](https://luxhpa.github.io). For the protocol specification, see
[docs/PROTOCOL.md](docs/PROTOCOL.md).

## Build

The build requires the .NET 10 SDK. LuxDSP, LuxPlayer and LuxDroid reference the library by relative path, so clone this
repository next to theirs.

```sh
git clone https://github.com/LuxHPA/luxprotocol.git
dotnet build luxprotocol/LuxProtocol.slnx -c Release
dotnet test luxprotocol/LuxProtocol.slnx
```

## License

GPL-3.0-or-later, see [LICENSE](LICENSE).
