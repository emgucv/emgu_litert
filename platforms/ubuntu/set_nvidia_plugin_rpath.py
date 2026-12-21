#!/usr/bin/env python3
"""Rewrite the RPATH of LiteRT's NVIDIA plugins (libLiteRtCompilerPlugin_Nvidia.so, libLiteRtDispatch_Nvidia.so) in place.

Called by platforms/ubuntu/{24.04,26.04}/bazel_build_litert after it copies them. Bazel leaves an RPATH of its own sandbox
folders ($ORIGIN/../../_solib_x86_64/... and ...runfiles/...), then LiteRT's -Wl,-rpath $ORIGIN and /usr/lib/x86_64-linux-gnu
(litert/vendors/nvidia/{compiler,dispatch}/BUILD; the submodule is not edited). The result here is

    $ORIGIN:/usr/lib/wsl/lib[:the absolute folders the plugin had, e.g. /usr/lib/x86_64-linux-gnu]

- $ORIGIN first: the NuGet packages put libcudart.so.12 (CUDA 12.9) and libtensorrt_rtx.so.1 next to the plugins.
- /usr/lib/wsl/lib before /usr/lib/x86_64-linux-gnu: under WSL2 that is where NVIDIA's driver for WSL puts libcuda.so.1, and
  libcudart, which loads libcuda.so.1 with dlopen, searches the DT_RPATH of the libraries that loaded it - so with
  /usr/lib/x86_64-linux-gnu first, a native Linux NVIDIA driver package installed in WSL (libnvidia-compute-*, which Ubuntu's
  nvidia-cuda-toolkit pulls in) gave "no CUDA-capable device". The folder doesn't exist elsewhere, where it costs nothing, so
  every build gets it and the packages don't depend on where they were built.

The new string is written over the old one in .dynstr (it is always shorter: Bazel's folders are long), padded with NULs, so
no tool (patchelf, chrpath) is needed. It stays a DT_RPATH (not DT_RUNPATH), which applies to the libraries loaded through it.
"""
import struct
import sys

WSL_LIB = "/usr/lib/wsl/lib"
DT_NULL, DT_RPATH, DT_RUNPATH = 0, 15, 29


def new_rpath(old):
    keep = []
    for entry in old.split(":"):
        # Bazel's own folders ($ORIGIN/../_solib..., $ORIGIN/x.so.runfiles/...) and $ORIGIN itself are dropped (it goes first).
        if not entry or entry.startswith("$ORIGIN") or entry == WSL_LIB or entry in keep:
            continue
        keep.append(entry)
    return ":".join(["$ORIGIN", WSL_LIB] + keep)


def rewrite(path):
    with open(path, "r+b") as f:
        data = bytearray(f.read())
        if data[:4] != b"\x7fELF" or data[4] != 2 or data[5] != 1:
            sys.exit(f"{path}: not a 64-bit little-endian ELF file")
        shoff, = struct.unpack_from("<Q", data, 0x28)
        shentsize, shnum = struct.unpack_from("<HH", data, 0x3A)
        sections = [struct.unpack_from("<IIQQQQIIQQ", data, shoff + i * shentsize) for i in range(shnum)]
        SHT_DYNAMIC = 6
        dynamic = [s for s in sections if s[1] == SHT_DYNAMIC]
        if len(dynamic) != 1:
            sys.exit(f"{path}: expected one .dynamic section, found {len(dynamic)}")
        _, _, _, _, dyn_off, dyn_size, link, _, _, entsize = dynamic[0]
        strtab_off = sections[link][4]
        strtab_size = sections[link][5]
        found = None
        string_refs = []  # other entries whose value is a .dynstr offset (DT_NEEDED, DT_SONAME)
        for off in range(dyn_off, dyn_off + dyn_size, entsize or 16):
            tag, val = struct.unpack_from("<qQ", data, off)
            if tag == DT_NULL:
                break
            if tag in (DT_RPATH, DT_RUNPATH):
                if found is not None:
                    sys.exit(f"{path}: more than one RPATH/RUNPATH entry")
                found = (tag, val)
            elif tag in (1, 14):  # DT_NEEDED, DT_SONAME
                string_refs.append(val)
        if found is None:
            sys.exit(f"{path}: no RPATH to rewrite")
        start = strtab_off + found[1]
        end = data.index(b"\0", start)
        if end >= strtab_off + strtab_size:
            sys.exit(f"{path}: RPATH string runs past .dynstr")
        # A linker may share string tails: refuse if another entry points inside the RPATH string.
        if any(found[1] < ref <= found[1] + (end - start) for ref in string_refs):
            sys.exit(f"{path}: another dynamic entry shares the RPATH string; it can't be rewritten in place")
        old = data[start:end].decode()
        new = new_rpath(old)
        if len(new) > len(old):
            sys.exit(f"{path}: the new RPATH ({new}) is longer than the old one ({old}); it can't be rewritten in place")
        data[start:end] = new.encode() + b"\0" * (len(old) - len(new))
        f.seek(0)
        f.write(data)
        kind = "RPATH" if found[0] == DT_RPATH else "RUNPATH"
        print(f"{path}: {kind} {new}")


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit("usage: set_nvidia_plugin_rpath.py <library.so>...")
    for library in sys.argv[1:]:
        rewrite(library)
