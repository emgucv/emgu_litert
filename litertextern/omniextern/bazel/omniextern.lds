/* Version script for libomniextern.so on Linux (//omniextern:omniextern; Android uses bazel_android's): only Emgu's C API
 * (omniextern.h) is exported. -fvisibility=hidden covers only omniextern.cc, so without this every symbol of the
 * statically linked LiteRT-LM runtime, Abseil, protobuf, TFLite and XNNPACK was exported, and --gc-sections could drop
 * none of it (as LiteRT-LM's own litert_lm_c_api_linux.lds does for liblitert-lm.so). */
{
  global:
    omniextern_*;
  local:
    *;
};
