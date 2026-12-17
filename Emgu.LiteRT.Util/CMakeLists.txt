# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

INSTALL(
  DIRECTORY
  ${CMAKE_CURRENT_SOURCE_DIR}
  DESTINATION .
  COMPONENT emgulitert_source
  FILES_MATCHING 
  PATTERN "*.shproj"
  PATTERN "*.projitems"
  PATTERN "*.csproj"
  PATTERN "*.cs"
  PATTERN "*.resx"
  PATTERN "README.md"
  PATTERN "Directory.Build.props"
  PATTERN ".svn" EXCLUDE
  PATTERN "obj" EXCLUDE
  PATTERN "CMakeFiles" EXCLUDE
  PATTERN "${PROJECT_NAME}.dir" EXCLUDE
  )

IF (DOTNET_FOUND)
  PROJECT(Emgu.LiteRT.Util)
  BUILD_DOTNET_PROJ(${PROJECT_NAME} "${CMAKE_CURRENT_SOURCE_DIR}/NetStandard/Emgu.LiteRT.Util.csproj" "" ALL)
  # Sign the native libraries (root CMakeLists.txt) before any managed project copies them.
  IF(TARGET Emgu.LiteRT.SignNative)
    ADD_DEPENDENCIES(${PROJECT_NAME} Emgu.LiteRT.SignNative)
  ENDIF()

  INSTALL(
    DIRECTORY
    ${LIBRARY_OUTPUT_PATH}/Build/Emgu.LiteRT.Util
    DESTINATION ${CPACK_PACKAGE_CLI_FOLDER}
    COMPONENT emgulitert_binary)
ENDIF()
