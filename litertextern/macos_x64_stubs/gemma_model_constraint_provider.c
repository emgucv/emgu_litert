/*
 * macOS x86_64 stand-in for LiteRT-LM's prebuilt libGemmaModelConstraintProvider.dylib, which Google ships for arm64 only
 * (LiteRT-LM/prebuilt/macos_arm64). liblitert-lm.dylib for x86_64 links against it (the symbols are LiteRT-LM's C API in
 * runtime/components/constrained_decoding/gemma_model_constraint_provider.h), and without it the library doesn't load.
 * The provider is only for constrained decoding (tool calls), which is therefore off on Intel Macs: a request logs a
 * warning and creating the provider returns NULL, as LiteRT-LM's own CMake stub (cmake/patches/stubs) does.
 * Built into a dylib by platforms/macos/bazel_build_macos for the x86_64 pass only.
 */
#include <stddef.h>
#include <stdio.h>

void* LiteRtLmGemmaModelConstraintProvider_Create(const char* serialized_sp_model_proto, size_t serialized_sp_model_proto_len,
                                                  const int** stop_token_ids, const size_t* stop_token_lengths,
                                                  size_t num_stop_lists) {
    fprintf(stderr, "[LiteRT-LM WARN] The Gemma constraint provider is not available on macOS x86_64: constrained decoding is off.\n");
    return NULL;
}

void LiteRtLmGemmaModelConstraintProvider_Destroy(void* provider) {}

void* LiteRtLmGemmaModelConstraintProvider_CreateConstraintFromTools(void* provider, const char* json_tools_str,
                                                                     const void* options) {
    return NULL;
}

void LiteRtLmConstraint_Destroy(void* constraint) {}
