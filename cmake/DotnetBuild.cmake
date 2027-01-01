# --------------------------------------------------------
#  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

# Runs a "dotnet build" command, and when it fails prints what could explain it. BUILD_DOTNET_PROJ
# (cmake/modules/CSharpMacros.cmake) builds with it:
#
#   cmake -P DotnetBuild.cmake -- <command> [argument...]
#
# Two Buildbot builds ("litert pro" #13 and #14) had a dotnet build that stopped in the middle with exit code 1, no error
# and no "Build FAILED" summary, so the log didn't say why. A failed command still fails here, and nothing is retried.

CMAKE_MINIMUM_REQUIRED(VERSION 3.16)

SET(_command)
SET(_found_separator OFF)
MATH(EXPR _last "${CMAKE_ARGC} - 1")
FOREACH(_i RANGE ${_last})
  IF(_found_separator)
    # A semicolon in an argument would otherwise split it in two.
    STRING(REPLACE ";" "\\;" _argument "${CMAKE_ARGV${_i}}")
    LIST(APPEND _command "${_argument}")
  ELSEIF("${CMAKE_ARGV${_i}}" STREQUAL "--")
    SET(_found_separator ON)
  ENDIF()
ENDFOREACH()
IF(NOT _command)
  MESSAGE(FATAL_ERROR "usage: cmake -P DotnetBuild.cmake -- <command> [argument...]")
ENDIF()

STRING(TIMESTAMP _start "%s" UTC)
# The output isn't captured: it goes straight to the log, and MSBuild nodes that outlive the build can't hold this up.
EXECUTE_PROCESS(COMMAND ${_command} RESULT_VARIABLE _result)
IF("${_result}" STREQUAL "0")
  RETURN()
ENDIF()
STRING(TIMESTAMP _end "%s" UTC)
MATH(EXPR _seconds "${_end} - ${_start}")

CMAKE_HOST_SYSTEM_INFORMATION(RESULT _memory QUERY AVAILABLE_PHYSICAL_MEMORY)
CMAKE_HOST_SYSTEM_INFORMATION(RESULT _virtual_memory QUERY AVAILABLE_VIRTUAL_MEMORY)
MESSAGE("---- dotnet build failed: exit code ${_result} after ${_seconds} s; free memory now: ${_memory} MB physical, ${_virtual_memory} MB virtual.")
MESSAGE("     Without an error or a \"Build FAILED\" summary above, the process ended abruptly: it crashed or something ended it.")

# MSBuild writes an unhandled exception to MSBuild_*.failure.txt, in MSBUILDDEBUGPATH or its temporary folder.
SET(_patterns)
FOREACH(_folder "$ENV{MSBUILDDEBUGPATH}" "$ENV{TEMP}" "$ENV{TMPDIR}" "/tmp")
  IF(NOT "${_folder}" STREQUAL "")
    FILE(TO_CMAKE_PATH "${_folder}" _folder)
    LIST(APPEND _patterns "${_folder}/MSBuild_*.failure.txt" "${_folder}/MSBuildTemp*/MSBuild_*.failure.txt")
  ENDIF()
ENDFOREACH()
FILE(GLOB _failures ${_patterns})
IF(_failures)
  LIST(REMOVE_DUPLICATES _failures)
ENDIF()
SET(_found_failure OFF)
FOREACH(_failure ${_failures})
  FILE(TIMESTAMP "${_failure}" _time "%s" UTC)
  IF(_time AND NOT _time LESS _start)
    SET(_found_failure ON)
    FILE(READ "${_failure}" _text LIMIT 8000)
    MESSAGE("---- ${_failure}:\n${_text}")
  ENDIF()
ENDFOREACH()
IF(NOT _found_failure)
  MESSAGE("---- No MSBuild failure file from this build.")
ENDIF()

IF(CMAKE_HOST_WIN32)
  # Crashes (.NET, native, Windows Error Reporting) and low memory, from the event logs, since the build started.
  MATH(EXPR _milliseconds "(${_seconds} + 5) * 1000")
  SET(_since "TimeCreated[timediff(@SystemTime) <= ${_milliseconds}]")
  SET(_crashes "*[System[Provider[@Name='.NET Runtime' or @Name='Application Error' or @Name='Windows Error Reporting'] and ${_since}]]")
  SET(_low_memory "*[System[Provider[@Name='Microsoft-Windows-Resource-Exhaustion-Detector'] and ${_since}]]")
  FOREACH(_log Application System)
    IF(_log STREQUAL "Application")
      SET(_query "${_crashes}")
    ELSE()
      SET(_query "${_low_memory}")
    ENDIF()
    EXECUTE_PROCESS(
      COMMAND wevtutil qe ${_log} "/q:${_query}" /c:5 /rd:true /f:text
      RESULT_VARIABLE _query_result OUTPUT_VARIABLE _events ERROR_VARIABLE _query_error TIMEOUT 60)
    STRING(STRIP "${_events}" _events)
    IF(NOT "${_query_result}" STREQUAL "0")
      MESSAGE("---- The ${_log} event log could not be read (${_query_result}): ${_query_error}")
    ELSEIF("${_events}" STREQUAL "")
      MESSAGE("---- No crash or low memory event in the ${_log} event log since the build started.")
    ELSE()
      MESSAGE("---- ${_log} event log since the build started:\n${_events}")
    ENDIF()
  ENDFOREACH()
ENDIF()

MESSAGE(FATAL_ERROR "dotnet build failed with exit code ${_result}")
