# --------------------------------------------------------
#  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

#IF(HAVE_WINDESKTOP OR HAVE_WINDESKTOP_LITE)
#  #MESSAGE(STATUS "MSBUILD_EXECUTABLE_40: ${MSBUILD_EXECUTABLE_40}")
#  IF(NOT ("${MSBUILD_EXECUTABLE_150}" STREQUAL ""))
#    SET(MSBUILD_EXECUTABLE ${MSBUILD_EXECUTABLE_150})
#  ELSE()
#    MESSAGE(STATUS "Not able to find MSBUILD 150, Documentation build may not produce the right output.")
#  ENDIF()
#ENDIF()

# ----------------------------------------------------------------------------
#  The Sandcastle documentation (Emgu.LiteRT.Document): the .chm, a web site and a Word file of the .NET Standard
#  libraries. Off by default since 2027-01-01, when the documentation build became DocFX's (below):
#  -DEMGU_LITERT_SANDCASTLE_BUILD:BOOL=TRUE, with EMGU_LITERT_DOCUMENTATION_BUILD, builds it as well.
# ----------------------------------------------------------------------------
IF(NOT EMGU_LITERT_SANDCASTLE_BUILD)
  MESSAGE(STATUS "EMGU_LITERT_SANDCASTLE_BUILD is off, skipping the Sandcastle documentation projects.")
ELSEIF("${MSBUILD_EXECUTABLE}" STREQUAL "")
  MESSAGE(STATUS "MSBUILD_EXECUTABLE NOT FOUND, skipping documentation projects.")
ELSE()
  IF(HAVE_WINDESKTOP_LITE)
    PROJECT(Emgu.LiteRT.Document)

    # Emgu.LiteRT.html.shfbproj's own HelpFileFormat is "HtmlHelp1, Website", so this first
    # pass produces both the .chm and the website in one build. Emgu.LiteRT.OpenXml.shfbproj is
    # a separate, dedicated copy of it with PresentationStyle/HelpFileFormat hardcoded to OpenXml
    # for the second pass, rather than overriding those two properties at build time: SHFB's
    # BuildHelp MSBuild task (SandcastleHelpFileBuilder.targets) never forwards a plain
    # /property:PresentationStyle=.../property:HelpFileFormat=... global override to the
    # underlying SandcastleProject, so such an override is silently ignored and SHFB just
    # rebuilds the project's own default format again - meaning that never actually produced
    # OpenXml (Word) output. A single pass can't build HtmlHelp1/Website and OpenXml together
    # either way: SHFB ties HelpFileFormat to PresentationStyle, and no style supports all three
    # (confirmed via SHFB error BE0074 - VS2013 supports HtmlHelp1/MSHelpViewer/Website; OpenXml
    # supports only OpenXml), so a second, separate project file is required.
    ADD_CUSTOM_TARGET(
       ${PROJECT_NAME} ALL
       COMMAND ${MSBUILD_EXECUTABLE} /p:Configuration=Release ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.html.shfbproj
       COMMAND ${MSBUILD_EXECUTABLE} /p:Configuration=Release ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.OpenXml.shfbproj
       SOURCES ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.html.shfbproj ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.OpenXml.shfbproj
    )
    # Both projects document the assemblies of every project in Solution/Windows.Desktop/Emgu.LiteRT.sln (Directory.Build.props,
    # DocumentationSources) and do not build them: keep this list the same as its csproj files. The top level CMakeLists.txt
    # adds this folder after theirs, so IF(TARGET) sees every one this configuration builds.
    FOREACH(DOCUMENTED_ASSEMBLY
        Emgu.LiteRT.Util Emgu.LiteRT Emgu.TF.Lite Emgu.TF.Lite.Models Emgu.TF.Lite.ImageIO
        Emgu.LiteRT.Models Emgu.LiteRT.Models.CV
        Emgu.LiteRT.LM Emgu.LiteRT.LM.Models Emgu.LiteRT.LM.Extensions.AI
        Emgu.LiteRT.LM.Agents Emgu.LiteRT.LM.Agents.CV Emgu.LiteRT.LM.Agents.Documents Emgu.LiteRT.LM.Agents.Mcp
        Emgu.LiteRT.LM.Chat Emgu.LiteRT.LM.Chat.Sqlite Emgu.LiteRT.LM.Server)
      IF(TARGET ${DOCUMENTED_ASSEMBLY})
        ADD_DEPENDENCIES(${PROJECT_NAME} ${DOCUMENTED_ASSEMBLY})
      ELSE()
        MESSAGE(STATUS "${PROJECT_NAME}: there is no ${DOCUMENTED_ASSEMBLY} target to wait for.")
      ENDIF()
    ENDFOREACH()

    INSTALL(
      FILES
      "${CMAKE_CURRENT_SOURCE_DIR}/../Help/Emgu.LiteRT.Documentation.chm"
      DESTINATION .
      COMPONENT emgulitert_document
      )
  ENDIF()
ENDIF()

# ----------------------------------------------------------------------------
#  The DocFX web site (Emgu.LiteRT.DocFX): every library in one site, the MAUI libraries too.
#
#  Sandcastle (above) documents the .NET Standard libraries and makes the .chm; it can't take the MAUI libraries
#  (see Directory.Build.props). DocFX reads the built assemblies and their XML files - the .NET Standard build of the
#  libraries, the Windows build of the MAUI ones - so every project is built first. Given the projects instead, it
#  forces the MAUI projects' target framework on the .NET Standard projects they reference and those fail to compile
#  (DocFX 2.82, 2027-01-01). The site goes to Help/docfx; look at it with "docfx serve Help/docfx".
#  "docfx pdf" then prints the API reference to Help/docfx/api/Emgu.LiteRT.Documentation.pdf (docfx.json's fileMetadata:
#  the api table of contents only, so there is one file): 91 to 96 MB and three minutes with 26 libraries. It drives a
#  headless Chromium through Playwright, which it downloads the first time. The package's documentation component is
#  that PDF.
#  DocFX is a .NET global tool: when it is not installed, the target installs it first ("dotnet tool install -g docfx",
#  docfx/EnsureDocFX.cmake; from nuget.org, so that build needs the network). An installed one is used as it is.
# ----------------------------------------------------------------------------
IF(HAVE_WINDESKTOP_LITE AND DOTNET_EXECUTABLE)
  PROJECT(Emgu.LiteRT.DocFX)

  FIND_PROGRAM(DOCFX_EXECUTABLE docfx HINTS "$ENV{USERPROFILE}/.dotnet/tools" "$ENV{HOME}/.dotnet/tools")
  IF(DOCFX_EXECUTABLE)
    SET(EMGU_LITERT_DOCFX_EXECUTABLE "${DOCFX_EXECUTABLE}")
  ELSE()
    # Where "dotnet tool install -g" puts it.
    IF(WIN32)
      FILE(TO_CMAKE_PATH "$ENV{USERPROFILE}/.dotnet/tools/docfx.exe" EMGU_LITERT_DOCFX_EXECUTABLE)
    ELSE()
      SET(EMGU_LITERT_DOCFX_EXECUTABLE "$ENV{HOME}/.dotnet/tools/docfx")
    ENDIF()
    MESSAGE(STATUS "docfx NOT FOUND: the ${PROJECT_NAME} target will install it to ${EMGU_LITERT_DOCFX_EXECUTABLE}")
  ENDIF()

  # The projects of Solution/Windows.Desktop/Emgu.LiteRT.sln (keep in step with it and with the list above) ...
  SET(EMGU_LITERT_DOCFX_NETSTANDARD_PROJECTS
      Emgu.LiteRT.Util Emgu.LiteRT Emgu.TF.Lite Emgu.TF.Lite.Models Emgu.TF.Lite.ImageIO Emgu.LiteRT.Models Emgu.LiteRT.Models.CV
      Emgu.LiteRT.LM Emgu.LiteRT.LM.Models Emgu.LiteRT.LM.Extensions.AI
      Emgu.LiteRT.LM.Agents Emgu.LiteRT.LM.Agents.CV Emgu.LiteRT.LM.Agents.Documents Emgu.LiteRT.LM.Agents.Mcp
      Emgu.LiteRT.LM.Chat Emgu.LiteRT.LM.Chat.Sqlite Emgu.LiteRT.LM.Server)
  # ... and the MAUI libraries, which have no .NET Standard build.
  SET(EMGU_LITERT_DOCFX_MAUI_PROJECTS
      Emgu.LiteRT.LM.Maui Emgu.LiteRT.LM.Maui.Documents Emgu.LiteRT.LM.Maui.Mcp Emgu.LiteRT.LM.Maui.OpenAI
      Emgu.LiteRT.LM.Maui.Claude Emgu.LiteRT.LM.Maui.Apple Emgu.LiteRT.LM.Maui.Images Emgu.LiteRT.LM.Maui.CV
      Emgu.LiteRT.Models.CV.Maui)

  # Only the projects that are part of this build: a library that was not built has no assembly to read.
  SET(EMGU_LITERT_DOCFX_ASSEMBLY_ROOT "${LIBRARY_OUTPUT_PATH}/Build")
  SET(EMGU_LITERT_DOCFX_DEPENDENCIES)
  SET(EMGU_LITERT_DOCFX_ASSEMBLY_LIST)
  FOREACH(EMGU_LITERT_DOCFX_PROJECT ${EMGU_LITERT_DOCFX_NETSTANDARD_PROJECTS})
    IF(TARGET ${EMGU_LITERT_DOCFX_PROJECT})
      LIST(APPEND EMGU_LITERT_DOCFX_DEPENDENCIES ${EMGU_LITERT_DOCFX_PROJECT})
      LIST(APPEND EMGU_LITERT_DOCFX_ASSEMBLY_LIST
           "            \"${EMGU_LITERT_DOCFX_PROJECT}/AnyCPU/${DEFAULT_CS_CONFIG}/netstandard2.0/${EMGU_LITERT_DOCFX_PROJECT}.dll\"")
    ENDIF()
  ENDFOREACH()
  FOREACH(EMGU_LITERT_DOCFX_PROJECT ${EMGU_LITERT_DOCFX_MAUI_PROJECTS})
    IF(TARGET ${EMGU_LITERT_DOCFX_PROJECT})
      LIST(APPEND EMGU_LITERT_DOCFX_DEPENDENCIES ${EMGU_LITERT_DOCFX_PROJECT})
      LIST(APPEND EMGU_LITERT_DOCFX_ASSEMBLY_LIST
           "            \"${EMGU_LITERT_DOCFX_PROJECT}/AnyCPU/${DEFAULT_CS_CONFIG}/${EMGU_LITERT_MAUI_WINDOWS_SRC_FOLDER}/${EMGU_LITERT_DOCFX_PROJECT}.dll\"")
    ENDIF()
  ENDFOREACH()
  STRING(REPLACE ";" ",\n" EMGU_LITERT_DOCFX_ASSEMBLIES "${EMGU_LITERT_DOCFX_ASSEMBLY_LIST}")
  GET_FILENAME_COMPONENT(EMGU_LITERT_DOCFX_OUTPUT "${CMAKE_CURRENT_SOURCE_DIR}/../Help/docfx" ABSOLUTE)
  SET(EMGU_LITERT_DOCFX_PDF_NAME "Emgu.LiteRT.Documentation.pdf")
  STRING(TIMESTAMP EMGU_LITERT_DOCFX_YEAR "%Y")
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/docfx/docfx.json.in ${CMAKE_CURRENT_SOURCE_DIR}/docfx/docfx.json @ONLY)

  # The namespace summaries are Sandcastle's (Directory.Build.props), written as a DocFX overwrite file, so there is
  # one list of them.
  FILE(READ ${CMAKE_CURRENT_SOURCE_DIR}/Directory.Build.props EMGU_LITERT_DOCFX_PROPS)
  STRING(REGEX MATCHALL "<NamespaceSummaryItem name=\"Emgu[^\"]*\"[^>]*>[^<]*</NamespaceSummaryItem>" EMGU_LITERT_DOCFX_NAMESPACE_ITEMS "${EMGU_LITERT_DOCFX_PROPS}")
  SET(EMGU_LITERT_DOCFX_NAMESPACES "")
  FOREACH(EMGU_LITERT_DOCFX_NAMESPACE_ITEM ${EMGU_LITERT_DOCFX_NAMESPACE_ITEMS})
    STRING(REGEX REPLACE "^<NamespaceSummaryItem name=\"([^\"]*)\"[^>]*>([^<]*)</NamespaceSummaryItem>$" "\\1" EMGU_LITERT_DOCFX_NAMESPACE "${EMGU_LITERT_DOCFX_NAMESPACE_ITEM}")
    STRING(REGEX REPLACE "^<NamespaceSummaryItem name=\"([^\"]*)\"[^>]*>([^<]*)</NamespaceSummaryItem>$" "\\2" EMGU_LITERT_DOCFX_NAMESPACE_SUMMARY "${EMGU_LITERT_DOCFX_NAMESPACE_ITEM}")
    STRING(REPLACE "&lt;" "<" EMGU_LITERT_DOCFX_NAMESPACE_SUMMARY "${EMGU_LITERT_DOCFX_NAMESPACE_SUMMARY}")
    STRING(REPLACE "&gt;" ">" EMGU_LITERT_DOCFX_NAMESPACE_SUMMARY "${EMGU_LITERT_DOCFX_NAMESPACE_SUMMARY}")
    STRING(REPLACE "&quot;" "\"" EMGU_LITERT_DOCFX_NAMESPACE_SUMMARY "${EMGU_LITERT_DOCFX_NAMESPACE_SUMMARY}")
    STRING(REPLACE "&amp;" "&" EMGU_LITERT_DOCFX_NAMESPACE_SUMMARY "${EMGU_LITERT_DOCFX_NAMESPACE_SUMMARY}")
    STRING(APPEND EMGU_LITERT_DOCFX_NAMESPACES "---\nuid: ${EMGU_LITERT_DOCFX_NAMESPACE}\nsummary: *content\n---\n${EMGU_LITERT_DOCFX_NAMESPACE_SUMMARY}\n\n")
  ENDFOREACH()
  FILE(WRITE ${CMAKE_CURRENT_SOURCE_DIR}/docfx/namespaces.md "${EMGU_LITERT_DOCFX_NAMESPACES}")

  # The api folder is emptied first: a page of a type that no longer exists would stay in the site.
  ADD_CUSTOM_TARGET(
     ${PROJECT_NAME} ALL
     COMMAND ${CMAKE_COMMAND} "-DDOCFX_EXECUTABLE=${EMGU_LITERT_DOCFX_EXECUTABLE}" "-DDOTNET_EXECUTABLE=${DOTNET_EXECUTABLE}" -P ${CMAKE_CURRENT_SOURCE_DIR}/docfx/EnsureDocFX.cmake
     COMMAND ${CMAKE_COMMAND} -E rm -rf ${CMAKE_CURRENT_SOURCE_DIR}/docfx/api ${EMGU_LITERT_DOCFX_OUTPUT}
     COMMAND ${EMGU_LITERT_DOCFX_EXECUTABLE} metadata ${CMAKE_CURRENT_SOURCE_DIR}/docfx/docfx.json
     COMMAND ${EMGU_LITERT_DOCFX_EXECUTABLE} build ${CMAKE_CURRENT_SOURCE_DIR}/docfx/docfx.json
     COMMAND ${EMGU_LITERT_DOCFX_EXECUTABLE} pdf ${CMAKE_CURRENT_SOURCE_DIR}/docfx/docfx.json
     WORKING_DIRECTORY ${CMAKE_CURRENT_SOURCE_DIR}/docfx
     COMMENT "Building the DocFX site into ${EMGU_LITERT_DOCFX_OUTPUT}"
     SOURCES ${CMAKE_CURRENT_SOURCE_DIR}/docfx/docfx.json.in ${CMAKE_CURRENT_SOURCE_DIR}/docfx/index.md ${CMAKE_CURRENT_SOURCE_DIR}/docfx/toc.yml ${CMAKE_CURRENT_SOURCE_DIR}/docfx/EnsureDocFX.cmake ${CMAKE_CURRENT_SOURCE_DIR}/docfx/images/logo.svg ${CMAKE_CURRENT_SOURCE_DIR}/docfx/images/favicon.png
  )
  IF(EMGU_LITERT_DOCFX_DEPENDENCIES)
    ADD_DEPENDENCIES(${PROJECT_NAME} ${EMGU_LITERT_DOCFX_DEPENDENCIES})
  ENDIF()

  INSTALL(
    FILES
    "${EMGU_LITERT_DOCFX_OUTPUT}/api/${EMGU_LITERT_DOCFX_PDF_NAME}"
    DESTINATION .
    COMPONENT emgulitert_document
    )
ENDIF()
