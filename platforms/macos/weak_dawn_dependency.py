#!/usr/bin/env python3
# Makes @rpath/libwebgpu_dawn.dylib an optional (weak) dependency of a thin 64-bit Mach-O dylib, in place:
#
#   weak_dawn_dependency.py [--if-linked] <dylib>
#
# --if-linked: leave a library alone that doesn't link Dawn, and accept one that links it without using any of it (an
# omniextern for x86_64 does); the default is an error for both, so a changed layout is noticed.
#
# liblitert-lm.dylib and libomniextern.dylib link Google's prebuilt Dawn because LiteRT-LM's WebGPU top-k sampler
# calls it, and dyld refuses to load them without it. Nothing on macOS reaches the sampler unless LiteRT's WebGPU
# accelerator (libLiteRtWebGpuAccelerator.dylib, which needs Dawn itself) is installed, so the libraries are made to load
# without Dawn; Dawn then ships with the WebGPU accelerator in the optional Emgu.LiteRT.WebGPU.runtime.* packages.
#
# A Bazel linkopt can't do it: Bazel names the dependency itself (-lwebgpu_dawn, before any linkopt), and the linker
# keeps the first mention of a library. So this edits the finished library, two things:
#   - the LC_LOAD_DYLIB of Dawn becomes LC_LOAD_WEAK_DYLIB;
#   - every _wgpu* symbol in the bind and lazy bind opcodes gets BIND_SYMBOL_FLAGS_WEAK_IMPORT, so dyld binds the symbols of
#     a missing Dawn to NULL instead of failing.
# Both edits keep every size, so no offset moves. The signature is invalid afterwards: sign again (codesign -f -s -).
# Needs LC_DYLD_INFO(_ONLY) opcodes, which `ld` writes for a macOS 11 deployment target (not chained fixups).
import struct
import sys

DAWN = b'@rpath/libwebgpu_dawn.dylib'
LC_LOAD_DYLIB = 0x0C
LC_LOAD_WEAK_DYLIB = 0x80000018
LC_DYLD_INFO = 0x22
LC_DYLD_INFO_ONLY = 0x80000022
BIND_OPCODE_SET_SYMBOL_TRAILING_FLAGS_IMM = 0x40
BIND_SYMBOL_FLAGS_WEAK_IMPORT = 0x1


def uleb_end(data, i):
    while data[i] & 0x80:
        i += 1
    return i + 1


def weaken_binds(data, start, size):
    """Sets the weak import flag on every _wgpu* symbol of one bind opcode stream; returns how many."""
    count = 0
    i = start
    end = start + size
    while i < end:
        byte = data[i]
        opcode = byte & 0xF0
        i += 1
        if opcode == BIND_OPCODE_SET_SYMBOL_TRAILING_FLAGS_IMM:
            j = i
            while data[j]:
                j += 1
            if data[i:j].startswith(b'_wgpu'):
                data[i - 1] = byte | BIND_SYMBOL_FLAGS_WEAK_IMPORT
                count += 1
            i = j + 1
        elif opcode in (0x20, 0x60, 0x70, 0x80, 0xA0):  # opcodes with one ULEB128 operand
            i = uleb_end(data, i)
        elif opcode == 0xC0:  # DO_BIND_ULEB_TIMES_SKIPPING_ULEB: two
            i = uleb_end(data, uleb_end(data, i))
    return count


def main(path, if_linked):
    data = bytearray(open(path, 'rb').read())
    magic, = struct.unpack_from('<I', data, 0)
    if magic != 0xFEEDFACF:
        sys.exit('%s: not a thin 64-bit Mach-O file (lipo -thin first)' % path)
    ncmds, = struct.unpack_from('<I', data, 16)
    offset = 32
    loads = 0
    info = None
    for _ in range(ncmds):
        cmd, size = struct.unpack_from('<II', data, offset)
        if cmd == LC_LOAD_DYLIB:
            name_offset, = struct.unpack_from('<I', data, offset + 8)
            if data[offset + name_offset:offset + size].split(b'\0')[0] == DAWN:
                struct.pack_into('<I', data, offset, LC_LOAD_WEAK_DYLIB)
                loads += 1
        elif cmd in (LC_DYLD_INFO, LC_DYLD_INFO_ONLY):
            info = struct.unpack_from('<10I', data, offset + 8)
        offset += size
    if loads == 0 and if_linked:
        print('%s: does not link Dawn, left as it is' % path)
        return
    if loads != 1 or info is None:
        sys.exit('%s: expected one load command for %s and dyld info opcodes (found %d, info %s)'
                 % (path, DAWN.decode(), loads, 'yes' if info else 'no'))
    bind_off, bind_size, lazy_off, lazy_size = info[2], info[3], info[6], info[7]
    weakened = weaken_binds(data, bind_off, bind_size) + weaken_binds(data, lazy_off, lazy_size)
    if weakened == 0 and not if_linked:
        sys.exit('%s: no _wgpu* symbol is bound from Dawn' % path)
    open(path, 'wb').write(data)
    print('%s: Dawn is a weak dependency now (%d weak symbols); sign it again' % (path, weakened))


if __name__ == '__main__':
    args = [a for a in sys.argv[1:] if a != '--if-linked']
    if len(args) != 1:
        sys.exit(__doc__)
    main(args[0], len(args) != len(sys.argv) - 1)
