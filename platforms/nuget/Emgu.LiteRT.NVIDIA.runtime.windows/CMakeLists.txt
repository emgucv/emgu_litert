# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

# LiteRT's NVIDIA plugins (lib\runtimes\win-x64\nvidia, built by bazel_build_litert.ps1 when it finds CUDA 12.9 and
# TENSORRT_RTX_ROOT), depending on NVIDIA's runtimes: Emgu.runtime.windows.tensorrt.rtx and Emgu CV's Emgu.runtime.windows.cuda.rt.
IF(WIN32 AND HAVE_WINDOWS_LITERT_NVIDIA)
  PROJECT(Emgu.LiteRT.NVIDIA.runtime.windows.nuget)
  get_filename_component(NUGET_OUTPUT_DIR ${CMAKE_CURRENT_SOURCE_DIR} DIRECTORY)
  BUILD_NUGET_PACKAGE(${PROJECT_NAME}
    "${CMAKE_CURRENT_SOURCE_DIR}/../../../Emgu.LiteRT/NetStandard/Emgu.LiteRT.csproj"
    "${CMAKE_CURRENT_SOURCE_DIR}/Package.nuspec"
    "${NUGET_OUTPUT_DIR}" "${CMAKE_CURRENT_SOURCE_DIR}")
  IF(TARGET Emgu.LiteRT.LM.runtime.windows.nuget)
    ADD_DEPENDENCIES(${PROJECT_NAME} Emgu.LiteRT.LM.runtime.windows.nuget)
  ENDIF()
  IF(TARGET Emgu.runtime.windows.tensorrt.rtx.nuget)
    ADD_DEPENDENCIES(${PROJECT_NAME} Emgu.runtime.windows.tensorrt.rtx.nuget)
  ENDIF()
  IF(TARGET Emgu.runtime.windows.cuda.rt.nuget)
    ADD_DEPENDENCIES(${PROJECT_NAME} Emgu.runtime.windows.cuda.rt.nuget)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND)
    EMGU_SIGN_NUGET(${PROJECT_NAME} "${NUGET_OUTPUT_DIR}/${EMGU_LITERT_NVIDIA_WINDOWS_NUGET_ID}.${EMGU_LITERT_LM_PACKAGE_VERSION}${TENSORFLOW_VERSION_SUFFIX}.nupkg")
  ENDIF()
  IF(ENABLE_SOLUTION_FOLDERS)
    SET_TARGET_PROPERTIES(${PROJECT_NAME} PROPERTIES FOLDER "NUGET")
  ENDIF()
ENDIF()
