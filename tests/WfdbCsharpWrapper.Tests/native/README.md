# WFDB native test libraries

These shared libraries are built from the PhysioNet WFDB 10.7.0 C library. They support the bundled local fixtures and are built without libcurl or libFLAC. Linux builds target glibc 2.28 or later. Windows builds use the system Universal C Runtime.

The rebuild script uses `-fsigned-char` because the WFDB 10.7.0 format 24 reader relies on signed bytes to decode negative samples.

The [corresponding WFDB source](source/wfdb-10.7.0/) and its [GNU Library General Public License](source/wfdb-10.7.0/COPYING.LIB) are included. Notices for the Windows build toolchain are in [`licenses/`](licenses/). The source files are unchanged from the official release archive. The rebuild script generates the configured headers. [PhysioNet WFDB 10.7.0 release](https://physionet.org/content/wfdb/10.7.0/)

## Rebuild

Use Python 3, Zig 0.15.2 for Linux and Windows, and Apple Clang with a macOS SDK for macOS. Run this from the repository root on a Mac with both toolchains available.

```sh
python3 tests/WfdbCsharpWrapper.Tests/native/build.py
```

Use `--rid` to rebuild a single target. Repeat it to select several targets. Use `--zig` or `--clang` if the compiler is outside your path. The script builds in a temporary directory and copies the shared libraries into their RID directories. [Zig 0.15.2 downloads](https://ziglang.org/download/#release-0.15.2)

The upstream source archive is `wfdb-10.7.0.tar.gz` with SHA-256 `a12b9c87cf69bb3e759c4c6ab946f82b9fafdc62f3c8022db8a629bb2732d4b6`. [Official source archive](https://physionet.org/physiotools/archives/wfdb-10.7/wfdb-10.7.0.tar.gz)
