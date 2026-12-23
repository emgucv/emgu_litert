# ---------------------------------------------------------------------------
# Merges every static library of a build tree into one archive.
#
# The WebAssembly build of tfliteextern runs this after linking: a .NET app gets one file (NativeFileReference) instead of the
# ~100 archives of TFLite, XNNPACK, abseil and the rest. Variables:
#   AR           the archiver (Emscripten's emar)
#   BUILD_DIR    the CMake build tree
#   OUTPUT_FILE  the merged archive
# ---------------------------------------------------------------------------
FILE(GLOB_RECURSE ARCHIVES RELATIVE "${BUILD_DIR}" "${BUILD_DIR}/*.a")
SET(MERGED "tfliteextern_merged.a")
LIST(REMOVE_ITEM ARCHIVES "${MERGED}")
FILE(REMOVE "${BUILD_DIR}/${MERGED}")

# An MRI script, not "ar q": addlib keeps members of the same name from different libraries.
SET(SCRIPT "create ${MERGED}\n")
FOREACH(ARCHIVE ${ARCHIVES})
  STRING(APPEND SCRIPT "addlib ${ARCHIVE}\n")
ENDFOREACH()
STRING(APPEND SCRIPT "save\nend\n")
FILE(WRITE "${BUILD_DIR}/tfliteextern_merge.mri" "${SCRIPT}")

EXECUTE_PROCESS(
  COMMAND "${AR}" -M
  WORKING_DIRECTORY "${BUILD_DIR}"
  INPUT_FILE "${BUILD_DIR}/tfliteextern_merge.mri"
  RESULT_VARIABLE RESULT)
IF(NOT RESULT EQUAL 0 OR NOT EXISTS "${BUILD_DIR}/${MERGED}")
  MESSAGE(FATAL_ERROR "Could not merge the static libraries of ${BUILD_DIR} (${AR}: ${RESULT})")
ENDIF()
FILE(RENAME "${BUILD_DIR}/${MERGED}" "${OUTPUT_FILE}")
LIST(LENGTH ARCHIVES ARCHIVE_COUNT)
MESSAGE(STATUS "Merged ${ARCHIVE_COUNT} static libraries into ${OUTPUT_FILE}")
