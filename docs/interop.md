# C# and native WFDB interop

The wrapper calls the native WFDB C library through handwritten [P/Invoke declarations](../src/WfdbCsharpWrapper/PInvoke.cs). The native test libraries use WFDB 10.7.0. See [native setup](native-setup.md) for locating and loading the library for your platform.

## Native types and ownership

- `Signal` and `Annotation` use `CLong` for the C `long` fields in the bindings. C `long` is 32 bits on Windows and 64 bits on 64-bit Linux and macOS. The managed sample-count and time properties still expose 32-bit values and use checked conversions. [Microsoft’s native type guidance](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.clong?view=net-10.0)
- When adding a binding, check the installed `wfdb.h` for the exact type, field order, and exported symbol. WFDB 10.7 provides separate symbols for functions compiled with `WFDB_LARGETIME`. [WFDB large time values](https://physionet.org/physiotools/wpg/wpg_35.htm)
- The annotation auxiliary payload returned by WFDB is length-prefixed and can point to native storage reused by later reads. Read `Annotation.Aux` while the data is current and retain the managed string if needed later. The current setter assumes ownership of the pointer, so avoid assigning it on annotations returned by the reader. [WFDB annotation structures](https://archive.physionet.org/physiotools/wpg/wpg_30.htm)

## Session lifetime

WFDB keeps state for open files, positions, and frequency conversions in the process. Serialize calls within a process. Disposing a `Record` calls `Wfdb.Quit()`, which closes native files and resets shared state. Consume any deferred reads before closing the record or annotator.

## Upstream reference

The managed API focuses on reading records, samples, and annotations. The upstream guides describe the complete C API, including record creation and annotation writing.

- [WFDB Programmer’s Guide (PDF)](https://physionet.org/physiotools/wpg/wpg.pdf)
- [WFDB Programmer’s Guide (HTML)](https://physionet.org/physiotools/wpg/wpg_toc.htm)
- [WFDB Applications Guide](https://physionet.org/physiotools/wag/)
- [WFDB format specification](https://wfdb.io/spec/file-structure)
