# Linux: liblitert-lm.so and libomniextern.so from one LiteRT-LM runtime, as on Android (litertextern/omniextern/
# bazel_android), but with liblitert-lm.so exporting only what libomniextern.so uses. platforms/ubuntu/*/bazel_build_litert
# stage this package into the LiteRT-LM workspace as omniextern_linux/, with bazel_android's omniextern.lds and
# litert_lm.lds and bazel_ios's static_archives.bzl, next to omniextern/ (whose omniextern.cc and omniextern.h it compiles).
#
# Built as two linkshared cc_binaries (//c:litert-lm and //omniextern:omniextern), each library carries its own static
# copy of the runtime (17.8 + 11.3 MB stripped, LiteRT-LM v0.19.0, x64). Android's way - liblitert-lm.so exports the
# whole runtime and libomniextern.so links against it - came to 37.5 + 4.4 MB here: with ~32,000 symbols exported,
# --gc-sections can't drop the runtime's unused code. So the libraries are linked twice:
#   1. :litert_lm_full exports everything (bazel_android's litert_lm.lds) and :omniextern_probe links against it;
#   2. :litert_lm_exports lists the symbols the probe takes from it (nm), and :litert_lm exports only those and the C API
#      (litert_lm_*, in LITERT_LM_C_API_1.0, as LiteRT-LM's own litert_lm_c_api_linux.lds), so :omniextern links
#      against a liblitert-lm.so the linker could still trim: 17.9 + 3.5 MB.
# The list follows LiteRT-LM by itself; --no-undefined fails the link of :omniextern if it ever misses a symbol.
# Both keep their file names, so the Emgu.LiteRT.LM and Emgu.LiteRT.Runtime packages are unchanged.

load(":static_archives.bzl", "static_archives")

package(default_visibility = ["//visibility:public"])

# Emgu's C API over the OmniEngine, with the models it can load (as //omniextern:omniextern and
# //omniextern_android:omniextern_lib: keep the three lists the same).
cc_library(
    name = "omniextern_lib",
    srcs = [
        "//omniextern:omniextern.cc",
        "//omniextern:omniextern.h",
    ],
    copts = ["-fvisibility=hidden"],
    deps = [
        "//omni:omni_engine",
        "//omni:omni_session",
        "//omni/speech2text:parakeet_tdt",
        "//omni/speech2text:qwen3_asr",
        "//omni/text2image:bonsai_flux2",
        "//omni/text2image:flux2_klein",
        "//omni/text2speech:kokoro",
        "//omni/text2speech:tts_session",
        "//omni:omni_registry",
        "//c:engine_internal",
        "//runtime/proto:speech2text_session_config_cc_proto",
        "//runtime/proto:text2image_session_config_cc_proto",
        "//runtime/proto:text2speech_session_config_cc_proto",
        "@com_google_absl//absl/status",
        "@com_google_absl//absl/status:statusor",
        "@com_google_absl//absl/strings",
    ],
    alwayslink = True,
)

# The Rust components the C API links, which cc_shared_library doesn't (see static_archives.bzl).
static_archives(
    name = "engine_archives",
    dep = "//c:engine",
    path_contains = [
        "/crate_index__",
        "/rustlib/",
        "/runtime/components/rust/",
        "/runtime/components/tool_use/rust/",
        "/runtime/components/tool_use/antlr/",
        "/tokenizers_cpp/",
        "/allocator_library/",
    ],
)

filegroup(
    name = "engine_archives_filelist",
    srcs = [":engine_archives"],
    output_group = "filelist",
)

# What both libraries use comes from liblitert-lm.so, so libomniextern.so doesn't link a second copy - except protobuf,
# which liblitert-lm.so never exports (litert_lm.lds; see bazel_android) and each library links itself.
LITERT_LM_EXPORTS_FILTER = [
    "//:__subpackages__",
    "@com_google_absl//:__subpackages__",
]

LINK_FLAGS = [
    "-Wl,--no-undefined",
    "-Wl,--gc-sections",
    "-Wl,-Bsymbolic",
    # ($ORIGIN, not $$ORIGIN: user_link_flags aren't make-expanded.)
    "-Wl,-rpath,$ORIGIN",
]

# 1. Everything exported, only to find out what libomniextern.so needs.
cc_shared_library(
    name = "litert_lm_full",
    additional_linker_inputs = [
        ":engine_archives",
        ":engine_archives_filelist",
        ":litert_lm.lds",
    ],
    exports_filter = LITERT_LM_EXPORTS_FILTER,
    shared_lib_name = "full/liblitert-lm.so",
    target_compatible_with = ["@platforms//os:linux"],
    user_link_flags = LINK_FLAGS + [
        "-Wl,--version-script=$(location :litert_lm.lds)",
        # The archives' paths, one per line (too many for $(locations)).
        "-Wl,@$(location :engine_archives_filelist)",
    ],
    deps = ["//c:engine"],
)

cc_shared_library(
    name = "omniextern_probe",
    additional_linker_inputs = [":omniextern.lds"],
    dynamic_deps = [":litert_lm_full"],
    shared_lib_name = "full/libomniextern.so",
    target_compatible_with = ["@platforms//os:linux"],
    user_link_flags = LINK_FLAGS + ["-Wl,--version-script=$(location :omniextern.lds)"],
    deps = [":omniextern_lib"],
)

# 2. The version script of the real liblitert-lm.so: the C API and the symbols the probe imports from the full one.
genrule(
    name = "litert_lm_exports",
    srcs = [
        ":litert_lm_full",
        ":omniextern_probe",
    ],
    outs = ["litert_lm_exports.lds"],
    cmd = """
        LM=$$(echo $(execpaths :litert_lm_full) | tr ' ' '\\n' | grep '/liblitert-lm.so$$')
        OMNI=$$(echo $(execpaths :omniextern_probe) | tr ' ' '\\n' | grep '/libomniextern.so$$')
        DEFINED=$$(mktemp) && UNDEFINED=$$(mktemp)
        $(NM) -D --defined-only $$LM | awk '{print $$3}' | sed 's/@.*//' | sort -u > $$DEFINED
        $(NM) -D --undefined-only $$OMNI | awk '{print $$2}' | sed 's/@.*//' | sort -u > $$UNDEFINED
        {
            echo '/* Generated by //omniextern_linux:litert_lm_exports: the LiteRT-LM C API and what libomniextern.so uses. */'
            echo 'LITERT_LM_C_API_1.0 {'
            echo '  global:'
            echo '    litert_lm_*;'
            comm -12 $$DEFINED $$UNDEFINED | grep -v '^litert_lm_' | sed 's/^/    /; s/$$/;/'
            echo '  local:'
            echo '    *;'
            echo '};'
        } > $@
        rm -f $$DEFINED $$UNDEFINED
    """,
    target_compatible_with = ["@platforms//os:linux"],
    toolchains = ["@bazel_tools//tools/cpp:current_cc_toolchain"],
)

cc_shared_library(
    name = "litert_lm",
    additional_linker_inputs = [
        ":engine_archives",
        ":engine_archives_filelist",
        ":litert_lm_exports",
    ],
    exports_filter = LITERT_LM_EXPORTS_FILTER,
    shared_lib_name = "liblitert-lm.so",
    target_compatible_with = ["@platforms//os:linux"],
    user_link_flags = LINK_FLAGS + [
        "-Wl,--version-script=$(location :litert_lm_exports)",
        "-Wl,@$(location :engine_archives_filelist)",
    ],
    deps = ["//c:engine"],
)

cc_shared_library(
    name = "omniextern",
    additional_linker_inputs = [":omniextern.lds"],
    dynamic_deps = [":litert_lm"],
    shared_lib_name = "libomniextern.so",
    target_compatible_with = ["@platforms//os:linux"],
    user_link_flags = LINK_FLAGS + ["-Wl,--version-script=$(location :omniextern.lds)"],
    deps = [":omniextern_lib"],
)
