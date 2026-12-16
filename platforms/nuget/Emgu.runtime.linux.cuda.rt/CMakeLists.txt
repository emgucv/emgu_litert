# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

# NVIDIA's CUDA 12 runtime for Linux x64 (libcudart.so.12, from CUDA_HOME or /usr/local/cuda-12.9), versioned as the CUDA
# runtime library (version.json's cuda_cudart). The dependency of Emgu.LiteRT.NVIDIA.runtime.ubuntu-<version>-x64.
IF(NOT WIN32 AND HAVE_LINUX_CUDART_12)
  PROJECT(Emgu.runtime.linux.cuda.rt.nuget)
  get_filename_component(NUGET_OUTPUT_DIR ${CMAKE_CURRENT_SOURCE_DIR} DIRECTORY)
  BUILD_NUGET_PACKAGE(${PROJECT_NAME}
    "${CMAKE_CURRENT_SOURCE_DIR}/../../../Emgu.LiteRT/NetStandard/Emgu.LiteRT.csproj"
    "${CMAKE_CURRENT_SOURCE_DIR}/Package.nuspec"
    "${NUGET_OUTPUT_DIR}" "${CMAKE_CURRENT_SOURCE_DIR}")
  IF(EMGU_NUGET_SIGN_FOUND)
    EMGU_SIGN_NUGET(${PROJECT_NAME} "${NUGET_OUTPUT_DIR}/${EMGU_CUDART_LINUX_NUGET_ID}.${EMGU_CUDART_LINUX_VERSION}.nupkg")
  ENDIF()
  IF(ENABLE_SOLUTION_FOLDERS)
    SET_TARGET_PROPERTIES(${PROJECT_NAME} PROPERTIES FOLDER "NUGET")
  ENDIF()
ENDIF()
