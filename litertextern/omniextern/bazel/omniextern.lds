/* Version script for libomniextern.so built as //omniextern:omniextern on Linux (the Debian scripts; Ubuntu and Android use
 * bazel_linux and bazel_android, with bazel_android's omniextern.lds): only Emgu's C API
 * (omniextern.h) is exported. -fvisibility=hidden covers only omniextern.cc, so without this every symbol of the
 * statically linked LiteRT-LM runtime, Abseil, protobuf, TFLite and XNNPACK was exported, and --gc-sections could drop
 * none of it (as LiteRT-LM's own litert_lm_c_api_linux.lds does for liblitert-lm.so). */
{
  global:
    omniextern_*;
  local:
    *;
};
