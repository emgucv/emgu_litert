# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

IF(HAVE_LITE_BUILD)
  INSTALL(
    FILES
    "${CMAKE_CURRENT_SOURCE_DIR}/Directory.Build.props"
    "${CMAKE_CURRENT_SOURCE_DIR}/Program.cs"
    "${CMAKE_CURRENT_SOURCE_DIR}/CodingAgent.csproj"
    "${CMAKE_CURRENT_SOURCE_DIR}/README.md"
    DESTINATION Emgu.LiteRT.Example/CodingAgent/
    COMPONENT emgulitert_example_source
    )

  IF (DOTNET_FOUND)
    PROJECT(CodingAgent)
    BUILD_DOTNET_PROJ(${PROJECT_NAME} "${CMAKE_CURRENT_SOURCE_DIR}/${PROJECT_NAME}.csproj" "" ALL)
    ADD_DEPENDENCIES(${PROJECT_NAME} Emgu.LiteRT.LM Emgu.LiteRT.LM.Models Emgu.LiteRT.LM.Extensions.AI Emgu.LiteRT.LM.Agents)
  ENDIF()
ENDIF()
