# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

IF(HAVE_LITE_BUILD)
  INSTALL(
    DIRECTORY
    ${CMAKE_CURRENT_SOURCE_DIR}/Mac
    DESTINATION Emgu.LiteRT.Runtime
    COMPONENT emgulitert_source
    FILES_MATCHING 
    PATTERN "Emgu.TF.Lite.Runtime.Mac.shproj"
    PATTERN "Emgu.TF.Lite.Runtime.Mac.projitems"
    PATTERN ".svn" EXCLUDE
    PATTERN "obj" EXCLUDE
    PATTERN "CMakeFiles" EXCLUDE
    PATTERN "${PROJECT_NAME}.dir" EXCLUDE
    )
  INSTALL(
    DIRECTORY
    ${CMAKE_CURRENT_SOURCE_DIR}/Windows
    DESTINATION Emgu.LiteRT.Runtime
    COMPONENT emgulitert_source
    FILES_MATCHING 
    PATTERN "Emgu.TF.Lite.Runtime.Windows.shproj"
    PATTERN "Emgu.TF.Lite.Runtime.Windows.projitems"
    PATTERN ".svn" EXCLUDE
    PATTERN "obj" EXCLUDE
    PATTERN "CMakeFiles" EXCLUDE
    PATTERN "${PROJECT_NAME}.dir" EXCLUDE
    )
  INSTALL(
    DIRECTORY
    ${CMAKE_CURRENT_SOURCE_DIR}/Ubuntu
    DESTINATION Emgu.LiteRT.Runtime
    COMPONENT emgulitert_source
    FILES_MATCHING 
    PATTERN "Emgu.TF.Lite.Runtime.Ubuntu.shproj"
    PATTERN "Emgu.TF.Lite.Runtime.Ubuntu.projitems"
    PATTERN ".svn" EXCLUDE
    PATTERN "obj" EXCLUDE
    PATTERN "CMakeFiles" EXCLUDE
    PATTERN "${PROJECT_NAME}.dir" EXCLUDE
    )
  INSTALL(
    DIRECTORY
    ${CMAKE_CURRENT_SOURCE_DIR}/Debian
    DESTINATION Emgu.LiteRT.Runtime
    COMPONENT emgulitert_source
    FILES_MATCHING 
    PATTERN "Emgu.TF.Lite.Runtime.Debian.shproj"
    PATTERN "Emgu.TF.Lite.Runtime.Debian.projitems"
    PATTERN ".svn" EXCLUDE
    PATTERN "obj" EXCLUDE
    PATTERN "CMakeFiles" EXCLUDE
    PATTERN "${PROJECT_NAME}.dir" EXCLUDE
    )
ENDIF()

#IF(HAVE_IOS_LITE)
#  #APPLE IOS
#  INSTALL(
#    DIRECTORY
#    ${CMAKE_CURRENT_SOURCE_DIR}/ios
#    DESTINATION Emgu.LiteRT.Runtime
#    COMPONENT emgulitert_source
#    FILES_MATCHING 
#    PATTERN "Emgu.TF.Lite.Runtime.iOS.csproj"
#    PATTERN "*.cs"
#    PATTERN ".svn" EXCLUDE
#    PATTERN "obj" EXCLUDE
#    PATTERN "CMakeFiles" EXCLUDE
#    PATTERN "${PROJECT_NAME}.dir" EXCLUDE
#    )
#  IF(APPLE)
#    PROJECT(Emgu.TF.Lite.Runtime.iOS)
#    BUILD_CSPROJ(${PROJECT_NAME} "${CMAKE_CURRENT_SOURCE_DIR}/ios/${PROJECT_NAME}.csproj" "" ALL)
#    INSTALL(
#      FILES 
#      ${LIBRARY_OUTPUT_PATH}/${PROJECT_NAME}.xml
#      ${LIBRARY_OUTPUT_PATH}/${PROJECT_NAME}.dll 
#      DESTINATION ${CPACK_PACKAGE_CLI_FOLDER}
#      COMPONENT emgulitert_binary)
#  ENDIF()	
#ENDIF()

ADD_SUBDIRECTORY(Maui)
ADD_SUBDIRECTORY(WebAssembly)
