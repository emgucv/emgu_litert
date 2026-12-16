# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

# LiteRT's NVIDIA plugins for Ubuntu x64 (lib/runtimes/ubuntu-x64/nvidia, built by platforms/ubuntu/<version>/bazel_build_litert
# when it finds CUDA 12.9 and TENSORRT_RTX_ROOT), depending on NVIDIA's runtimes: Emgu.runtime.linux.tensorrt.rtx and
# Emgu.runtime.linux.cuda.rt, and on the matching Emgu.LiteRT.LM.runtime.ubuntu-<version>-x64 (its patched liblitert-lm.so).
IF(HAVE_UBUNTU_LITERT_NVIDIA)
  PROJECT(Emgu.LiteRT.NVIDIA.runtime.ubuntu.nuget)
  get_filename_component(NUGET_OUTPUT_DIR ${CMAKE_CURRENT_SOURCE_DIR} DIRECTORY)
  BUILD_NUGET_PACKAGE(${PROJECT_NAME}
    "${CMAKE_CURRENT_SOURCE_DIR}/../../../Emgu.LiteRT/NetStandard/Emgu.LiteRT.csproj"
    "${CMAKE_CURRENT_SOURCE_DIR}/Package.nuspec"
    "${NUGET_OUTPUT_DIR}" "${CMAKE_CURRENT_SOURCE_DIR}")
  FOREACH(EMGU_NVIDIA_DEPENDENCY Emgu.LiteRT.LM.runtime.ubuntu.nuget Emgu.runtime.linux.tensorrt.rtx.nuget Emgu.runtime.linux.cuda.rt.nuget)
    IF(TARGET ${EMGU_NVIDIA_DEPENDENCY})
      ADD_DEPENDENCIES(${PROJECT_NAME} ${EMGU_NVIDIA_DEPENDENCY})
    ENDIF()
  ENDFOREACH()
  IF(EMGU_NUGET_SIGN_FOUND)
    EMGU_SIGN_NUGET(${PROJECT_NAME} "${NUGET_OUTPUT_DIR}/${EMGU_LITERT_NVIDIA_UBUNTU_NUGET_ID}.${EMGU_LITERT_LM_PACKAGE_VERSION}${TENSORFLOW_VERSION_SUFFIX}.nupkg")
  ENDIF()
  IF(ENABLE_SOLUTION_FOLDERS)
    SET_TARGET_PROPERTIES(${PROJECT_NAME} PROPERTIES FOLDER "NUGET")
  ENDIF()
ENDIF()
