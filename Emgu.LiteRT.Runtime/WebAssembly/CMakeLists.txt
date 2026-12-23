# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

# Only with the native library (platforms/emscripten/cmake_build_litert) and the managed project it depends on.
IF(HAVE_WEBASSEMBLY_LITE AND TARGET Emgu.TF.Lite)
  PROJECT(Emgu.TF.Lite.runtime.webassembly)
  BUILD_DOTNET_PROJ(${PROJECT_NAME} "${CMAKE_CURRENT_SOURCE_DIR}/${PROJECT_NAME}.csproj" "/p:Platform=\"AnyCPU\"" ALL)
  ADD_DEPENDENCIES(${PROJECT_NAME} Emgu.TF.Lite)

  INSTALL(
    DIRECTORY
    ${LIBRARY_OUTPUT_PATH}/Build/Emgu.TF.Lite.runtime.webassembly
    DESTINATION ${CPACK_PACKAGE_CLI_FOLDER}
    COMPONENT emgulitert_binary)
ENDIF()
