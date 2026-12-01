# WfdbCsharpWrapper

WfdbCsharpWrapper is a handwritten C# interface to the native Waveform Database (WFDB) library. Use it to read waveform records, write digital samples in formats 16 and 212, and read and write standard WFDB annotations from .NET. The library also exposes low-level C bindings through `PInvoke`.

## Build and test

Install the .NET 10 SDK and run these commands from the repository root. The test project supplies WFDB for x64 and arm64 on Linux with glibc, Windows, and macOS. See the [native setup guide](docs/native-setup.md) for other targets and for using the wrapper in an application.

```sh
dotnet build WfdbCsharpWrapper.sln
dotnet test WfdbCsharpWrapper.sln --no-build
```

## Read a local record

Run this example from the repository root with the native library available to your application. The bundled record `100s` has two ECG channels sampled at 360 Hz.

```csharp
using System;
using WfdbCsharpWrapper;

using var waveform = new Record("examples/WfdbCsharpWrapper.Examples/data/100s");
waveform.Open();
Console.WriteLine($"{waveform.SamplingFrequency.Value} Hz");
Console.WriteLine($"First sample on channel 0 is {waveform[0].ReadNext().Adu} ADU");
```

## Repository layout

| Directory | Contents |
| --- | --- |
| [`src/`](src/) | C# wrapper and native bindings |
| [`tests/`](tests/) | NUnit tests and local WFDB fixtures |
| [`examples/`](examples/) | C# ports of WFDB examples and sample data |
| [`docs/`](docs/) | Setup, usage, and interop notes |
| [`devops/`](devops/) | Test settings shared by local runs and CI |

## Documentation

- [Quickstart](docs/quickstart.md) for reading and writing signals and annotations.
- [Native setup](docs/native-setup.md) for Linux, Windows, and macOS.
- [Interop notes](docs/interop.md) for contributors working on the C bindings.
- [NuGet packages and releases](docs/nuget.md) for downloading, installing, and building packages.
- [WFDB Programmer’s Guide (PDF)](https://physionet.org/physiotools/wpg/wpg.pdf) and [WFDB format specification](https://wfdb.io/spec/file-structure) for the upstream API and file formats.
