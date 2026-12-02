# Native WFDB setup

Install the .NET 10 SDK. The test project includes native WFDB libraries for the targets below. For applications referencing the wrapper, install a native WFDB C shared library matching the operating system and architecture of the .NET process. Run `dotnet --info` to check the host architecture.

| Platform | RID directories | Library |
| --- | --- | --- |
| Linux with glibc | `linux-x64`, `linux-arm64` | `libwfdb.so` |
| Windows | `win-x64`, `win-arm64` | `wfdb.dll` |
| macOS | `osx-x64`, `osx-arm64` | `libwfdb.dylib` |

Use a package for your platform or build from the [PhysioNet WFDB 10.7.0 source release](https://physionet.org/content/wfdb/10.7.0/). For Windows, use a native DLL built with MinGW as described in the [WFDB Windows quick start](https://archive.physionet.org/physiotools/wfdb-windows-quick-start.shtml).

## Build WFDB on Linux or macOS

With a C toolchain and `make` installed, run these commands from the extracted WFDB 10.7.0 source directory. The build can use libcurl for remote records and libFLAC for compressed signals when their development libraries are available.

```sh
wfdb_prefix="$HOME/.local/wfdb-10.7.0"
CFLAGS="-O2 -fsigned-char" ./configure --prefix="$wfdb_prefix"
make -C lib install
```

Look for the installed shared library under the prefix’s `lib` or `lib64` directory.

WFDB 10.7.0 needs signed `char` to read negative format 24 samples correctly on targets whose compilers default to unsigned `char`, including Linux arm64.

## Make the library available to .NET

The build copies the matching library from `tests/WfdbCsharpWrapper.Tests/native/<rid>/` beside the test assembly. It uses `RuntimeIdentifier` when specified and otherwise uses the .NET SDK host RID. For an additional target, put its library in the corresponding RID directory. See the [bundled libraries and rebuild instructions](../tests/WfdbCsharpWrapper.Tests/native/README.md).

The bundled libraries are built for local, uncompressed fixtures. They omit libcurl and libFLAC. The Linux builds target glibc 2.28 or later.

For applications referencing the wrapper, place the shared library beside the application assembly or install it in a directory searched by the OS loader. If .NET reports `DllNotFoundException`, check the filename, architecture, and availability of the native library’s dependencies.

## Run tests

Run the following from the repository root on any platform. The [shared test settings](../devops/tests.runsettings) keep fixture searches local. CI uses the same settings file.

```sh
dotnet test WfdbCsharpWrapper.sln --settings devops/tests.runsettings
```

From an IDE, open `WfdbCsharpWrapper.sln` and run the test project with the test output directory as its working directory. The build copies the fixtures there. Run WFDB tests serially because the native library shares process state.

The GitHub Actions run summary shows results by platform. The run's Artifacts section contains the TRX files with individual test results and failure details.
