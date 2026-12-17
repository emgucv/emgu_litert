# - Try to find the code signing command for Emgu
#
# defines
#
# EMGU_SIGN_EXECUTABLE - Path to the 'EmguSign.bat' command
# copyright (c) 2009 - 2021 Canming Huang support@emgu.com


SET(EMGU_SIGN_FOUND FALSE)

FIND_PROGRAM (OPENVSIXSIGNTOOL_EXECUTABLE 
NAMES OpenVsixSignTool 
PATHS
"C:/CodeSignTool"
CMAKE_FIND_ROOT_PATH_BOTH
)
IF (OPENVSIXSIGNTOOL_EXECUTABLE)
  SET (OPENVSIXSIGNTOOL_FOUND TRUE)
  file(TO_NATIVE_PATH ${OPENVSIXSIGNTOOL_EXECUTABLE} OPENVSIXSIGNTOOL_EXECUTABLE_NATIVE_PATH)
  MESSAGE(STATUS "Found OPENVSIXSIGNTOOL_EXECUTABLE : ${OPENVSIXSIGNTOOL_EXECUTABLE}")
  MESSAGE(STATUS "OPENVSIXSIGNTOOL_EXECUTABLE_NATIVE_PATH : ${OPENVSIXSIGNTOOL_EXECUTABLE_NATIVE_PATH}")
ELSE()
  SET (OPENVSIXSIGNTOOL_FOUND FALSE)
  SET (OPENVSIXSIGNTOOL_EXECUTABLE_NATIVE_PATH ${OPENVSIXSIGNTOOL_EXECUTABLE})
ENDIF()  


FIND_PROGRAM (EMGU_SIGN_EXECUTABLE 
NAMES EmguSign.bat 
PATHS
"C:/CodeSignTool"
CMAKE_FIND_ROOT_PATH_BOTH
)

FIND_PROGRAM (EMGU_NUGET_SIGN_EXECUTABLE 
NAMES EmguSignNuget.bat 
PATHS
"C:/CodeSignTool"
CMAKE_FIND_ROOT_PATH_BOTH
)

FIND_PROGRAM (EMGU_VSIX_SIGN_EXECUTABLE 
NAMES EmguSignVSIX.bat 
PATHS
"C:/CodeSignTool"
CMAKE_FIND_ROOT_PATH_BOTH
)

IF(EMGU_SIGN_EXECUTABLE)
  SET(EMGU_SIGN_FOUND TRUE)
  file(TO_NATIVE_PATH ${EMGU_SIGN_EXECUTABLE} EMGU_SIGN_EXECUTABLE_NATIVE_PATH)
  MESSAGE( STATUS "FOUND EMGU_SIGN_EXECUTABLE: ${EMGU_SIGN_EXECUTABLE}" )
ELSE()
  SET(EMGU_SIGN_EXECUTABLE_NATIVE_PATH ${EMGU_SIGN_EXECUTABLE})
ENDIF()

IF(EMGU_NUGET_SIGN_EXECUTABLE)
  SET(EMGU_NUGET_SIGN_FOUND TRUE)
  file(TO_NATIVE_PATH ${EMGU_NUGET_SIGN_EXECUTABLE} EMGU_NUGET_SIGN_EXECUTABLE_NATIVE_PATH)
  MESSAGE( STATUS "FOUND EMGU_NUGET_SIGN_EXECUTABLE: ${EMGU_NUGET_SIGN_EXECUTABLE}" )
ELSE()
  SET(EMGU_NUGET_SIGN_EXECUTABLE_NATIVE_PATH ${EMGU_NUGET_SIGN_EXECUTABLE})
ENDIF()

IF(EMGU_VSIX_SIGN_EXECUTABLE)
  SET(EMGU_VSIX_SIGN_FOUND TRUE)
  file(TO_NATIVE_PATH ${EMGU_VSIX_SIGN_EXECUTABLE} EMGU_VSIX_SIGN_EXECUTABLE_NATIVE_PATH)
  MESSAGE( STATUS "FOUND EMGU_VSIX_SIGN_EXECUTABLE: ${EMGU_VSIX_SIGN_EXECUTABLE}" )
ELSE()
  SET(EMGU_VSIX_SIGN_EXECUTABLE_NATIVE_PATH ${EMGU_VSIX_SIGN_EXECUTABLE})
ENDIF()

MACRO(EMGU_SIGN_BINARY target file_full_path)
  IF (EMGU_SIGN_FOUND AND SIGNTOOL_FOUND)
    GET_FILENAME_COMPONENT(EMGU_SIGN_WORKING_DIR ${file_full_path} DIRECTORY)
	GET_FILENAME_COMPONENT(EMGU_SIGN_FILE_NAME ${file_full_path} NAME)
    STRING(REGEX REPLACE "/" "\\\\" WIN_BINARY_FULL_PATH "${file_full_path}" )
    SET(SIGNED_BINARY_DIRECTORY "${EMGU_SIGN_WORKING_DIR}/signed")
    STRING(REGEX REPLACE "/" "\\\\" WIN_SIGNED_BINARY_DIRECTORY "${SIGNED_BINARY_DIRECTORY}")
    # This is its own CMake custom target's POST_BUILD command, so MSBuild/devenv can run it
    # concurrently with any other target - including a signed .NET project's PostBuildEvent
    # (see cmake/SignBinary.Targets.in / CMakeLists.txt's EMGU_LITERT_POST_PROCESS_BINARY).
    # Route through the same cmake/scripts/sign-with-lock.ps1 lock, or this native signing call
    # can still race a locked .NET one and fail with "SignerSign() failed" - seen failing
    # Emgu.LiteRT.LM.Agents in litert w/6 even after the .NET side alone was locked.
    IF(WIN32)
      file(TO_NATIVE_PATH "${CMAKE_SOURCE_DIR}/cmake/scripts/sign-with-lock.ps1" EMGU_SIGN_LOCK_SCRIPT_NATIVE_PATH)
      # -SkipIfSigned: a file that already has a valid signature is left alone, so a build signs
      # each native DLL once, not on every build. EmguSign.bat's work folder goes under the
      # build tree (one per source folder: win-x64 and win-x86 both have a tfliteextern.dll)
      # rather than a signed/ folder next to the binary in lib/, and EmguSign.bat itself copies
      # the signed file back over the input, so no copy_directory back is needed.
      file(RELATIVE_PATH EMGU_SIGN_RELATIVE_DIR "${CMAKE_SOURCE_DIR}" "${EMGU_SIGN_WORKING_DIR}")
      file(TO_NATIVE_PATH "${CMAKE_BINARY_DIR}/signed/${EMGU_SIGN_RELATIVE_DIR}" WIN_SIGNED_BINARY_DIRECTORY)
      add_custom_command(TARGET ${target}
        POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory "${CMAKE_BINARY_DIR}/signed/${EMGU_SIGN_RELATIVE_DIR}"
        COMMAND powershell.exe -NoProfile -ExecutionPolicy Bypass -File "${EMGU_SIGN_LOCK_SCRIPT_NATIVE_PATH}" -SignExecutable "${EMGU_SIGN_EXECUTABLE}" -InputFile "${WIN_BINARY_FULL_PATH}" -OutputDir "${WIN_SIGNED_BINARY_DIRECTORY}" -SignToolExecutable "${SIGNTOOL_EXECUTABLE}" -SkipIfSigned
        WORKING_DIRECTORY "${EMGU_SIGN_WORKING_DIR}"
        COMMENT "Signing ${file_full_path}")
    ELSE()
      add_custom_command(TARGET ${target}
        POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory ${WIN_SIGNED_BINARY_DIRECTORY}
        COMMAND ${EMGU_SIGN_EXECUTABLE} "${WIN_BINARY_FULL_PATH}" "${WIN_SIGNED_BINARY_DIRECTORY}" "${SIGNTOOL_EXECUTABLE}"
        COMMAND ${CMAKE_COMMAND} -E copy_directory ${SIGNED_BINARY_DIRECTORY} ${EMGU_SIGN_WORKING_DIR}  # Need this to copy the dlls that may have been overrided in other compile operation.
        WORKING_DIRECTORY "${EMGU_SIGN_WORKING_DIR}"
        COMMENT "Signing ${file_full_path}")
    ENDIF()
  ENDIF ()
ENDMACRO()

MACRO(EMGU_SIGN_NUGET target file_full_path)
  IF (EMGU_NUGET_SIGN_FOUND)
    GET_FILENAME_COMPONENT(EMGU_SIGN_WORKING_DIR ${file_full_path} DIRECTORY)
	GET_FILENAME_COMPONENT(EMGU_SIGN_FILE_NAME ${file_full_path} NAME)
    STRING(REGEX REPLACE "/" "\\\\" WIN_BINARY_FULL_PATH "${file_full_path}" )
    SET(SIGNED_BINARY_DIRECTORY "${EMGU_SIGN_WORKING_DIR}/signed")
    STRING(REGEX REPLACE "/" "\\\\" WIN_SIGNED_BINARY_DIRECTORY "${SIGNED_BINARY_DIRECTORY}")
    # Same cross-target signing race as EMGU_SIGN_BINARY above - route through the same lock.
    IF(WIN32)
      file(TO_NATIVE_PATH "${CMAKE_SOURCE_DIR}/cmake/scripts/sign-with-lock.ps1" EMGU_SIGN_LOCK_SCRIPT_NATIVE_PATH)
      add_custom_command(TARGET ${target}
        POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory ${SIGNED_BINARY_DIRECTORY}
        COMMAND powershell.exe -NoProfile -ExecutionPolicy Bypass -File "${EMGU_SIGN_LOCK_SCRIPT_NATIVE_PATH}" -SignExecutable "${EMGU_NUGET_SIGN_EXECUTABLE}" -InputFile "${WIN_BINARY_FULL_PATH}" -OutputDir "${WIN_SIGNED_BINARY_DIRECTORY}" -SignToolExecutable "${NUGET_EXECUTABLE}"
        COMMAND ${CMAKE_COMMAND} -E copy_directory ${SIGNED_BINARY_DIRECTORY} ${EMGU_SIGN_WORKING_DIR}  # Need this to copy the dlls that may have been overrided in other compile operation.
        WORKING_DIRECTORY "${EMGU_SIGN_WORKING_DIR}"
        COMMENT "Signing ${file_full_path}")
    ELSE()
      add_custom_command(TARGET ${target}
        POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E make_directory ${SIGNED_BINARY_DIRECTORY}
        COMMAND ${EMGU_NUGET_SIGN_EXECUTABLE} "${WIN_BINARY_FULL_PATH}" "${WIN_SIGNED_BINARY_DIRECTORY}" "${NUGET_EXECUTABLE}"
        COMMAND ${CMAKE_COMMAND} -E copy_directory ${SIGNED_BINARY_DIRECTORY} ${EMGU_SIGN_WORKING_DIR}  # Need this to copy the dlls that may have been overrided in other compile operation.
        WORKING_DIRECTORY "${EMGU_SIGN_WORKING_DIR}"
        COMMENT "Signing ${file_full_path}")
    ENDIF()
  ENDIF ()
ENDMACRO()

MARK_AS_ADVANCED(
  EMGU_SIGN_EXECUTABLE 
  EMGU_SIGN_FOUND 
  EMGU_SIGN_EXECUTABLE_NATIVE_PATH
  EMGU_VSIX_SIGN_EXECUTABLE
  EMGU_VSIX_SIGN_FOUND
  EMGU_VSIX_SIGN_EXECUTABLE_NATIVE_PATH
  OPENVSIXSIGNTOOL_EXECUTABLE
  OPENVSIXSIGNTOOL_EXECUTABLE_NATIVE_PATH
  EMGU_NUGET_SIGN_FOUND
  EMGU_NUGET_SIGN_EXECUTABLE
  EMGU_NUGET_SIGN_EXECUTABLE_NATIVE_PATH
  )

