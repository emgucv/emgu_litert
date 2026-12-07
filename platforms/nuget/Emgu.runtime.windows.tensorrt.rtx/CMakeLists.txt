# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

# NVIDIA's TensorRT for RTX runtime (tensorrt_rtx_1_7.dll), from the SDK in TENSORRT_RTX_ROOT, versioned as TensorRT-RTX
# (like Emgu CV's Emgu.runtime.windows.cuda.* packages, versioned as CUDA). The dependency of Emgu.LiteRT.NVIDIA.runtime.windows.
IF(WIN32 AND HAVE_WINDOWS_TENSORRT_RTX)
  PROJECT(Emgu.runtime.windows.tensorrt.rtx.nuget)
  get_filename_component(NUGET_OUTPUT_DIR ${CMAKE_CURRENT_SOURCE_DIR} DIRECTORY)
  BUILD_NUGET_PACKAGE(${PROJECT_NAME}
    "${CMAKE_CURRENT_SOURCE_DIR}/../../../Emgu.LiteRT/NetStandard/Emgu.LiteRT.csproj"
    "${CMAKE_CURRENT_SOURCE_DIR}/Package.nuspec"
    "${NUGET_OUTPUT_DIR}" "${CMAKE_CURRENT_SOURCE_DIR}")
  IF(EMGU_NUGET_SIGN_FOUND)
    EMGU_SIGN_NUGET(${PROJECT_NAME} "${NUGET_OUTPUT_DIR}/${EMGU_TENSORRT_RTX_NUGET_ID}.${EMGU_TENSORRT_RTX_VERSION}.nupkg")
  ENDIF()
  IF(ENABLE_SOLUTION_FOLDERS)
    SET_TARGET_PROPERTIES(${PROJECT_NAME} PROPERTIES FOLDER "NUGET")
  ENDIF()
ENDIF()
