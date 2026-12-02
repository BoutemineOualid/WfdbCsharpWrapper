# C# and native WFDB interop

The wrapper calls the native WFDB C library through handwritten [P/Invoke declarations](../src/WfdbCsharpWrapper/PInvoke.cs). The native test libraries use WFDB 10.7.0. See [native setup](native-setup.md) for locating and loading the library for your platform.

## Native types and ownership

- The interop layer marshals `WFDB_Siginfo` through an internal layout. Managed `Signal` values also carry the zero-based channel index assigned when the record opens. Duplicate or numeric descriptions do not affect that index.
- Signal and annotation bindings use `CLong` for C `long` fields. C `long` is 32 bits on Windows and 64 bits on 64-bit Linux and macOS. The managed sample-count and time properties expose 32-bit values and use checked conversions. [Microsoft’s native type guidance](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.clong?view=net-10.0)
- When adding a binding, check the installed `wfdb.h` for the exact type, field order, and exported symbol. WFDB 10.7 provides separate symbols for functions compiled with `WFDB_LARGETIME`. [WFDB large time values](https://physionet.org/physiotools/wpg/wpg_35.htm)
- Legacy WFDB seek and time-formatting exports take a C `long`. The managed methods that accept a C# `long` check that the argument fits the native type. For resampling, `PInvoke.SetInputFrequency` returns the native status code. The existing `PInvoke.setifreq` method discards it.
- `PInvoke.getann` copies WFDB’s length-prefixed auxiliary payload into managed storage. `Annotation.Aux` is available after later reads or after the stream closes. The property exposes ASCII text and rejects assignments over 255 encoded bytes. Use the wrapper’s `getann`, `putann`, and `ungetann` methods to marshal `Annotation` across the native boundary. [WFDB annotation structures](https://archive.physionet.org/physiotools/wpg/wpg_30.htm)

## Session lifetime

WFDB keeps state for open files, positions, and frequency conversions in the process. Serialize calls within a process. Disposing a `Record` calls `Wfdb.Quit()`, which closes native files and resets shared state. Consume any deferred reads before closing the record or annotator.

Copies of a managed input `Signal` share its read position. Opening a new native input session invalidates reads through signals from the previous session. Use low-level `PInvoke.isigopen` with WFDB's `+` syntax if you need to append signals to an existing native session.

## Upstream reference

The managed API reads records and samples and supports reading and writing standard WFDB annotations. Use the managed `Annotator` methods throughout an annotation session so the wrapper can track native stream indices.

`Record.Create` opens native signal output on the first frame. WFDB encodes the samples and generates the header, including initial values and checksums. The wrapper stages the files, sets the destination names and sample rate on the output header, and publishes the files after a checked native close. Writing the output rate directly into the generated header preserves the input session's time conversions. Use the managed `Record` methods for signal output while the record owns the native session. [Supported managed write formats](quickstart.md#write-digital-signals) · [WFDB output API](https://physionet.org/physiotools/wpg/wpg_18.htm)

- [WFDB Programmer’s Guide (PDF)](https://physionet.org/physiotools/wpg/wpg.pdf)
- [WFDB Programmer’s Guide (HTML)](https://physionet.org/physiotools/wpg/wpg_toc.htm)
- [WFDB Applications Guide](https://physionet.org/physiotools/wag/)
- [WFDB format specification](https://wfdb.io/spec/file-structure)
