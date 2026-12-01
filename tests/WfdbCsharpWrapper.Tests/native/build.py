"""Build the WFDB 10.7.0 shared libraries used by the test suite."""

import argparse
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent
SOURCE = ROOT / "source" / "wfdb-10.7.0"
SOURCES = ("wfdbinit.c", "annot.c", "signal.c", "calib.c", "wfdbio.c")
TARGETS = {
    "linux-x64": "x86_64-linux-gnu.2.28",
    "linux-arm64": "aarch64-linux-gnu.2.28",
    "win-x64": "x86_64-windows-gnu",
    "win-arm64": "aarch64-windows-gnu",
    "osx-x64": "x86_64",
    "osx-arm64": "arm64",
}


def configure(build):
    for source in SOURCE.iterdir():
        shutil.copyfile(source, build / source.name)

    header = (build / "wfdb.h0").read_text()
    for placeholder, value in (("WFDBMAJOR", "10"), ("WFDBMINOR", "7"), ("WFDBRELEASE", "0")):
        header = header.replace(placeholder, value)
    header = re.sub(r"^(#define WFDB_NETFILES(?:_LIBCURL)? )1", r"\g<1>0", header, flags=re.M)
    (build / "wfdb.h").write_text(header)
    (build / "wfdblib.h").write_text((build / "wfdblib.h0").read_text().replace("DBDIR", "."))


def build_library(build, rid, zig, clang, environment):
    target = TARGETS[rid]
    link_libraries = []
    if rid.startswith("osx-"):
        filename = "libwfdb.dylib"
        command = [clang, "-arch", target, "-mmacosx-version-min=12.0", "-dynamiclib",
                   "-install_name", "@rpath/libwfdb.dylib", "-current_version", "10.7.0"]
    elif rid.startswith("win-"):
        filename = "wfdb.dll"
        command = [zig, "cc", "-target", target, "-shared", "-DMSDOS", "-DNOMKSTEMP",
                   "-Wl,--export-all-symbols"]
    else:
        filename = "libwfdb.so"
        command = [zig, "cc", "-target", target, "-shared", "-fPIC", "-Wl,-soname,libwfdb.so"]
        link_libraries = ["-lm"]

    output = build / rid / filename
    output.parent.mkdir()
    command.extend([
        "-std=gnu11", "-O2", "-g0", "-fsigned-char", "-DNOVALUES_H", "-DWFDB_LARGETIME", '-DVERSION="10.7.0"',
        "-Wno-parentheses", "-Wno-return-type", "-Wno-dangling-else", "-Wno-implicit-int",
        "-Wno-date-time", "-o", str(output), *SOURCES, *link_libraries,
    ])
    subprocess.run(command, cwd=build, env=environment, check=True)
    return output


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--rid", action="append", choices=TARGETS, help="Build this RID instead of all RIDs.")
    parser.add_argument("--zig", default="zig", help="Path to Zig 0.15.2.")
    parser.add_argument("--clang", default="clang", help="Path to Apple Clang with a macOS SDK.")
    args = parser.parse_args()
    rids = args.rid or list(TARGETS)
    if any(not rid.startswith("osx-") for rid in rids):
        version = subprocess.check_output([args.zig, "version"], text=True).strip()
        if version != "0.15.2":
            parser.error(f"Expected Zig 0.15.2, found {version}.")

    environment = {**os.environ, "SOURCE_DATE_EPOCH": "1655683200"}
    with tempfile.TemporaryDirectory(prefix="wfdb-native-") as temporary:
        build = Path(temporary)
        configure(build)
        outputs = [build_library(build, rid, args.zig, args.clang, environment) for rid in dict.fromkeys(rids)]
        for output in outputs:
            destination = ROOT / output.parent.name / output.name
            destination.parent.mkdir(exist_ok=True)
            shutil.copyfile(output, destination)
            print(destination.relative_to(ROOT))


if __name__ == "__main__":
    main()
