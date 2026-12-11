# WfdbCsharpWrapper

WfdbCsharpWrapper is a handwritten C# interface to the native Waveform Database (WFDB) library. Use it to read waveform records, write digital samples in formats 8, 16, 24, 32, 61, 80, 160, 212, 310, and 311, and read and write standard WFDB annotations from .NET. The library also exposes low-level C bindings through `PInvoke`.

## Install

Download `WfdbCsharpWrapper.1.0.0.nupkg` into a `packages` directory in your .NET 10 application project, then run the following command from the project directory. [Download v1.0.0](https://github.com/BoutemineOualid/WfdbCsharpWrapper/releases/tag/v1.0.0)

```sh
dotnet add package WfdbCsharpWrapper --version 1.0.0 --source ./packages
```

The package contains the managed wrapper. Install the native WFDB shared library for your application's OS and architecture, then place it beside the application assembly or where the OS loader can find it. [Native setup](docs/native-setup.md)

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| `DllNotFoundException` | Check that the loader can find `wfdb.dll` on Windows, `libwfdb.so` on Linux, or `libwfdb.dylib` on macOS, along with its native dependencies. |
| `BadImageFormatException` or an incompatible architecture error | Run `dotnet --info` and match the native library to the application's process architecture, such as x64 or arm64. |
| WFDB cannot open a record | Pass its path without the `.hea` extension. Check the working directory for relative paths and keep the header with the signal files it names. To read annotations, supply the correct annotator extension, such as `atr`. |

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

## Write signal samples

Create a record, add channels, and write their digital samples in channel order. This example uses one sample per channel per frame. `Save()` publishes `capture.dat` and `capture.hea`.

```csharp
using WfdbCsharpWrapper;

using var output = Record.Create("capture", samplingFrequency: 250);
output.AddSignal();
output.AddSignal();
output.WriteFrame([291, -300]);
output.WriteFrame([-10, 2048]);
output.Save();
```

The example uses format 16. [Supported formats](docs/quickstart.md#write-digital-signals) · [Runnable writing examples](docs/quickstart.md#run-the-writing-examples)

## Write annotations

Open an annotator in write mode and write entries in sample order. This example creates `capture.notes` and adds a note at the second frame of the record above. Opening an output annotator replaces any existing file with the same extension.

```csharp
using WfdbCsharpWrapper;

var notes = new Annotator { Name = "notes", Stat = Stat.Write };
notes.Open("capture");
try
{
    notes.Write(new Annotation { Time = 1, Type = AnnotationCode.Note, Aux = "Reviewed" });
}
finally
{
    notes.Close();
}
```

See the [annotation quickstart](docs/quickstart.md#write-annotations) for the ordering rules and how to read the file back.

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
- [Runnable examples](docs/quickstart.md#run-the-wfdb-programmers-guide-examples) for the numbered guide examples and utility commands.
- [Native setup](docs/native-setup.md) for Linux, Windows, and macOS.
- [Interop notes](docs/interop.md) for contributors working on the C bindings.
- [NuGet packages and releases](docs/nuget.md) for downloading, installing, and building packages.
- [WFDB Programmer’s Guide (PDF)](https://physionet.org/physiotools/wpg/wpg.pdf) and [WFDB format specification](https://wfdb.io/spec/file-structure) for the upstream API and file formats.

## License

Copyright © 2009-2026 Oualid Boutemine.

The wrapper is distributed under the GNU Library General Public License, version 2 or later (`LGPL-2.0-or-later`). [License text](LICENSE) · [Bundled WFDB libraries and notices](tests/WfdbCsharpWrapper.Tests/native/README.md)
