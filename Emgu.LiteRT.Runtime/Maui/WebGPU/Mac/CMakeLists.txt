# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

IF(HAVE_MAUI_MAC_LITE AND APPLE)
  PROJECT(Emgu.LiteRT.WebGPU.runtime.maui.macos)
  INSTALL(
    DIRECTORY ${CMAKE_CURRENT_SOURCE_DIR}
    DESTINATION Emgu.LiteRT.Runtime/Maui/WebGPU/Mac
    COMPONENT emgulitert_source
    FILES_MATCHING
    PATTERN "Directory.Build.props"
    PATTERN "${PROJECT_NAME}.csproj"
    PATTERN ".svn" EXCLUDE
    PATTERN "obj" EXCLUDE
    PATTERN "CMakeFiles" EXCLUDE
    PATTERN "${PROJECT_NAME}.dir" EXCLUDE
    )
  SET(EXTRA_BUILD_FLAGS "/p:Platform=\"AnyCPU\"")

  BUILD_DOTNET_PROJ(${PROJECT_NAME} "${CMAKE_CURRENT_SOURCE_DIR}/${PROJECT_NAME}.csproj" "${EXTRA_BUILD_FLAGS}" ALL)

  ADD_DEPENDENCIES(${PROJECT_NAME} Emgu.LiteRT.LM.runtime.maui.macos)

  INSTALL(
    DIRECTORY
    ${LIBRARY_OUTPUT_PATH}/Build/Emgu.LiteRT.WebGPU.runtime.maui.macos
    DESTINATION ${CPACK_PACKAGE_CLI_FOLDER}
    COMPONENT emgulitert_binary)
ENDIF()
