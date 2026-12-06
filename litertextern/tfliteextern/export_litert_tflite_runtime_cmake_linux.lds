VERS_1.0 {

  /*
    Version script for libLiteRt.so built with LiteRT's CMake project on Linux when
    TFLITEEXTERN_LINK_LITERT is on (litertextern/tfliteextern/CMakeLists.txt swaps it in for
    litert/litert/build_common/export_litert_runtime_cmake_linux.lds, which hides every TfLite*
    function and LiteRtGetStatusString).

    It exports what the Bazel-built libLiteRt.so exports - the LiteRt* and TfLite* C APIs
    (litert/litert/build_common/export_litert_tflite_runtime_linux.lds) - plus the C options API
    (Lrt*) the CMake script adds, so one libLiteRt.so serves libtfliteextern.so (TfLite*),
    Emgu.LiteRT (LiteRt*, including LiteRtGetStatusString) and liblitert-lm.so.
  */

  global:

    /* All LiteRt C APIs */
    LiteRt*;
    kLiteRtRuntimeBuiltin;

    /* C options API (c/options/*.h) */
    Lrt*;

    /* All TfLite C APIs */
    _TfLite*;
    TfLite*;

  local:

    /* Hide everything else */
    *;
};
