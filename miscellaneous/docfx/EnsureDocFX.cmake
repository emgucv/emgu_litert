# --------------------------------------------------------
#  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------
# Run by the Emgu.LiteRT.DocFX target before DocFX itself:
#   cmake -DDOCFX_EXECUTABLE=<path> -DDOTNET_EXECUTABLE=<path> -P EnsureDocFX.cmake
# Installs DocFX as a .NET global tool (into ~/.dotnet/tools, from nuget.org: it needs the network once) when
# DOCFX_EXECUTABLE is not there yet. An installed DocFX is left as it is, whatever its version.
IF(EXISTS "${DOCFX_EXECUTABLE}")
  RETURN()
ENDIF()
IF(NOT DOTNET_EXECUTABLE)
  MESSAGE(FATAL_ERROR "DocFX is not installed (${DOCFX_EXECUTABLE}) and there is no dotnet to install it with.")
ENDIF()
MESSAGE(STATUS "DocFX not found at ${DOCFX_EXECUTABLE}: installing it with \"dotnet tool install -g docfx\"")
EXECUTE_PROCESS(COMMAND "${DOTNET_EXECUTABLE}" tool install -g docfx RESULT_VARIABLE EMGU_DOCFX_INSTALL_RESULT)
IF(NOT EMGU_DOCFX_INSTALL_RESULT EQUAL 0 OR NOT EXISTS "${DOCFX_EXECUTABLE}")
  MESSAGE(FATAL_ERROR "Installing DocFX failed (dotnet tool install -g docfx: ${EMGU_DOCFX_INSTALL_RESULT}; expected ${DOCFX_EXECUTABLE}).")
ENDIF()
