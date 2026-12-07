# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

# Emgu CV's CUDA runtime package (cudart64_12.dll, curand64_10.dll) for CUDA 12.9, which this repository's NVIDIA plugins are
# built with: Emgu CV publishes 12.8.100 but no 12.9. Built from the CUDA 12.9 toolkit (CUDA_PATH_V12_9, or its default
# folder) when it is installed.
IF(WIN32 AND HAVE_WINDOWS_CUDART_12)
  PROJECT(Emgu.runtime.windows.cuda.rt.nuget)
  get_filename_component(NUGET_OUTPUT_DIR ${CMAKE_CURRENT_SOURCE_DIR} DIRECTORY)
  BUILD_NUGET_PACKAGE(${PROJECT_NAME}
    "${CMAKE_CURRENT_SOURCE_DIR}/../../../Emgu.LiteRT/NetStandard/Emgu.LiteRT.csproj"
    "${CMAKE_CURRENT_SOURCE_DIR}/Package.nuspec"
    "${NUGET_OUTPUT_DIR}" "${CMAKE_CURRENT_SOURCE_DIR}")
  IF(EMGU_NUGET_SIGN_FOUND)
    EMGU_SIGN_NUGET(${PROJECT_NAME} "${NUGET_OUTPUT_DIR}/${EMGU_CUDART_NUGET_ID}.${EMGU_CUDART_VERSION}.nupkg")
  ENDIF()
  IF(ENABLE_SOLUTION_FOLDERS)
    SET_TARGET_PROPERTIES(${PROJECT_NAME} PROPERTIES FOLDER "NUGET")
  ENDIF()
ENDIF()
