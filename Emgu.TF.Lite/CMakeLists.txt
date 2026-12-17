# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

IF(HAVE_LITE_BUILD)
  INSTALL(
    DIRECTORY
    ${CMAKE_CURRENT_SOURCE_DIR}
    DESTINATION .
    COMPONENT emgulitert_source
    FILES_MATCHING 
    PATTERN "*.cs"
    PATTERN "*.shproj"
	PATTERN "*.csproj"
    PATTERN "*.projitems"
    PATTERN "*.resx"
    PATTERN "README.md"
	PATTERN "Directory.Build.props"
    PATTERN ".svn" EXCLUDE
    PATTERN "obj" EXCLUDE
    PATTERN "CMakeFiles" EXCLUDE
    PATTERN "${PROJECT_NAME}.dir" EXCLUDE
    PATTERN "*Unity*" EXCLUDE
    )
  
  IF (DOTNET_FOUND)
    # CMake target name, csproj file, AssemblyName, output DLL, nuget PackageId and C# namespace
    # are all Emgu.TF.Lite again (they briefly diverged to Emgu.LiteRT.Tflite).
    PROJECT(Emgu.TF.Lite)
    #MESSAGE("In Emgu.TF.Lite.Netstandard project now. HAVE_WINDESKTOP_X64: ${HAVE_WINDESKTOP_X64}")
    BUILD_DOTNET_PROJ(${PROJECT_NAME} "${CMAKE_CURRENT_SOURCE_DIR}/NetStandard/Emgu.TF.Lite.csproj" "" ALL)
    ADD_DEPENDENCIES(${PROJECT_NAME} Emgu.LiteRT.Util)

    # tfliteextern.dll is signed by Emgu.LiteRT.SignNative (root CMakeLists.txt) with the other
    # native libraries; Emgu.TF.Lite.dll by its own PostProcessBinary target (SignBinary.Targets).

    INSTALL(
      DIRECTORY
      ${LIBRARY_OUTPUT_PATH}/Build/Emgu.TF.Lite
      DESTINATION ${CPACK_PACKAGE_CLI_FOLDER}
      COMPONENT emgulitert_binary)
  	
  ENDIF()
ENDIF()
