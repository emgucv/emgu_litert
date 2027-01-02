# --------------------------------------------------------
# Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
# 
# Root CMake file for Emgu LiteRT
#
# From the off-tree build directory, invoke:
#   $ cmake <PATH_TO_EMGU_LITERT_ROOT>
#
# --------------------------------------------------------

CMAKE_MINIMUM_REQUIRED(VERSION 3.16)

SET(EMGU_LITERT_SOURCE_DIR "${CMAKE_CURRENT_SOURCE_DIR}")

PROJECT(emgulitert)

# ----------------------------------------------------------------------------
#  Autodetect if we are in a GIT repository
# ----------------------------------------------------------------------------
FIND_PROGRAM(GIT_PATH git)
FIND_PROGRAM(WC_PATH wc)
MARK_AS_ADVANCED(force GIT_PATH WC_PATH)
IF(GIT_PATH AND WC_PATH)
  MESSAGE(STATUS "Extracting Emgu LiteRT git version, please wait...")
  EXECUTE_PROCESS(
    WORKING_DIRECTORY  ${CMAKE_CURRENT_SOURCE_DIR}
    COMMAND ${GIT_PATH} log --oneline 
    COMMAND ${WC_PATH} -l
    OUTPUT_VARIABLE GITVERSION_RESULT)
  #MESSAGE(STATUS "COMMAND: ${GIT_PATH} log --oneline | ${WC_PATH} -l")
  STRING(REGEX REPLACE "^([0123456789]+).*" "\\1" EMGU_LITERT_GITVERSION "${GITVERSION_RESULT}")
  STRING(STRIP "${EMGU_LITERT_GITVERSION}" EMGU_LITERT_GITVERSION)
  IF(EMGU_LITERT_GITVERSION MATCHES "^$" OR EMGU_LITERT_GITVERSION MATCHES "^-")
    # This is NOT a git repository:
    SET(EMGU_LITERT_GITVERSION "0")
  ENDIF()
  MESSAGE(STATUS "Emgu LiteRT GIT VERSION: ${EMGU_LITERT_GITVERSION}")
ELSE()
  # We don't have git or wc:
  SET(EMGU_LITERT_GITVERSION "0")
ENDIF()
SET(LITERT_SOURCE_DIR "${CMAKE_CURRENT_SOURCE_DIR}/litert")
SET(LITERT_LM_SOURCE_DIR "${CMAKE_CURRENT_SOURCE_DIR}/LiteRT-LM")
SET(CMAKE_MODULE_PATH ${CMAKE_MODULE_PATH} "${CMAKE_CURRENT_SOURCE_DIR}/cmake/modules")

SET(CSC_PREFERRED_VERSION "16.0")
SET(CSC_TARGET_FRAMEWORK "" CACHE STRING "C# target framework")

#SET(CSC_PREFERRED_VERSION "4.0")
#IF((NOT NETFX_CORE) AND MSVC) 
#  #SET CSC 3.5 as the prefered compiler for EMGU TF
#  SET(CSC_TARGET_FRAMEWORK "3.5" CACHE STRING "C#  target framework")
#ELSE()
#  #SET CSC 4.5 (in the .Net framework 4.0 folder) as the prefered compiler for EMGU TF
#  SET(CSC_TARGET_FRAMEWORK "" CACHE STRING "C# target framework")
#ENDIF()

FIND_PACKAGE(CSharp REQUIRED)
MESSAGE(STATUS "DOTNET_FOUND: ${DOTNET_FOUND}")

# Minimum iOS version, shared by the native iOS build (platforms/ios/bazel_build_xcframework) and the managed
# projects' SupportedOSPlatformVersion, so they cannot drift apart.
file(STRINGS "${CMAKE_CURRENT_SOURCE_DIR}/cmake/ios_min_version.txt" EMGU_LITERT_IOS_MIN_VERSION LIMIT_COUNT 1)
string(STRIP "${EMGU_LITERT_IOS_MIN_VERSION}" EMGU_LITERT_IOS_MIN_VERSION)

# The bare net*-ios / net*-maccatalyst TFM binds to the newest iOS SDK in the installed .NET workload, which
# requires the matching Xcode. Pick the TFM platform version that the installed Xcode can build (as Emgu CV does);
# pass -DIOS_TFM_VERSION=... to override.
IF(CMAKE_HOST_APPLE AND NOT DEFINED IOS_TFM_VERSION)
  execute_process(
    COMMAND "${CMAKE_CURRENT_SOURCE_DIR}/platforms/macos/apple_tfm_version.sh"
    OUTPUT_VARIABLE IOS_TFM_VERSION
    OUTPUT_STRIP_TRAILING_WHITESPACE
  )
ELSEIF(NOT DEFINED IOS_TFM_VERSION)
  SET(IOS_TFM_VERSION "")
ENDIF()
MESSAGE(STATUS "iOS/MacCatalyst TFM platform version: '${IOS_TFM_VERSION}'; minimum iOS: ${EMGU_LITERT_IOS_MIN_VERSION}")
INCLUDE (CheckPlatform)
IF ( (IS_UBUNTU OR IS_DEBIAN) AND NOT (DOTNET_FOUND))
  MESSAGE(FATAL_ERROR "dotnet is required to build Emgu TF, please follow the instructions to install dotnet: https://dotnet.microsoft.com/download/dotnet")  
ENDIF()
#MESSAGE(STATUS "IS_UBUNTU: ${IS_UBUNTU}")
INCLUDE (CSharpMacros)
INCLUDE (LitertVersion)
MESSAGE(STATUS "LITERT_VERSION: ${LITERT_VERSION} ")
INCLUDE (LitertLmVersion)
MESSAGE(STATUS "LITERT_LM_VERSION: ${LITERT_LM_VERSION} ")
# Emgu.LiteRT.LM and Emgu.LiteRT.LM.runtime.windows (the C# wrapper and its native Windows runtime
# package - see EMGU_LITERT_LM_NUGET_ID/EMGU_LITERT_LM_WINDOWS_NUGET_ID below) are versioned
# with LiteRT-LM's own version (read directly from the LiteRT-LM/ submodule's version.bzl, the same
# way the overall CPACK_PACKAGE_VERSION is read from litert/version.bzl - unlike EMGU_TFLITE_
# PACKAGE_VERSION, there's no separate Bazel-fetched-vs-submodule ambiguity to resolve here, since
# liblitert-lm.dll is built directly from this submodule, not a separately-pinned dependency),
# instead of the main CPACK_PACKAGE_VERSION (LiteRT's own version) - they wrap a different Google
# project with its own, unrelated release numbering.
SET(EMGU_LITERT_LM_PACKAGE_VERSION "${LITERT_LM_VERSION}.${EMGU_LITERT_GITVERSION}")

SET(LICENSE_FILE_NAME "LICENSE")
MACRO(CHECK_LICENSE_TYPE)
  MESSAGE(STATUS "LICENSE FILE: ${CMAKE_CURRENT_SOURCE_DIR}/${LICENSE_FILE_NAME}")
  IF (WIN32)
    EXECUTE_PROCESS(COMMAND "findstr" "gpl" "${LICENSE_FILE_NAME}" WORKING_DIRECTORY ${CMAKE_CURRENT_SOURCE_DIR} OUTPUT_VARIABLE TMP)
  ELSE()	
    EXECUTE_PROCESS(COMMAND "grep" "gpl" "${LICENSE_FILE_NAME}" WORKING_DIRECTORY ${CMAKE_CURRENT_SOURCE_DIR} OUTPUT_VARIABLE TMP)
  ENDIF()
  
  STRING(STRIP "${TMP}" TMP)
  STRING(LENGTH "${TMP}" GPL_LICENSE_LENGTH)
  SET (LICENSE_TYPE "Dual License")
  IF(${GPL_LICENSE_LENGTH} EQUAL 0)
    SET(LICENSE_TYPE "Commercial")
  ENDIF()
  
  MESSAGE(STATUS "LICENSE_TYPE: ${LICENSE_TYPE}")
ENDMACRO()

CHECK_LICENSE_TYPE()
SET(NUGET_EMGU_URL "https://www.emgu.com")
SET(EMGUTF_MAIN_WEB_URL "${NUGET_EMGU_URL}/wiki/index.php/Emgu_TF")


IF(MSVC)
  set(ENABLE_SOLUTION_FOLDERS ON CACHE BOOL "Solution folder in Visual Studio")
ENDIF()

set_property(GLOBAL PROPERTY USE_FOLDERS ${ENABLE_SOLUTION_FOLDERS})

IF(WIN32)
  INCLUDE (FindCodeSign)
ENDIF()

# ----------------------------------------------------------------------------
#  Check if 32bit or 64-bit
# ----------------------------------------------------------------------------
INCLUDE (CheckTargetArch)
CHECK_TARGET_ARCH()

IF ( TARGET_ARCH_64 )
  IF (TARGET_ARM)
    SET(NUGET_NATIVE_PLATFORM_ID_ARCH "arm64")
  ELSE()
    SET(NUGET_NATIVE_PLATFORM_ID_ARCH "x64")
  ENDIF()
ELSE()
  IF (TARGET_ARM)
    SET(NUGET_NATIVE_PLATFORM_ID_ARCH "arm")
  ELSE()
    SET(NUGET_NATIVE_PLATFORM_ID_ARCH "x86")
  ENDIF()
ENDIF()

IF (WIN32)
  MESSAGE(STATUS "CMAKE_SYSTEM_NAME: ${CMAKE_SYSTEM_NAME}")
  IF(TARGET_ARCH_64)
    SET(EMGU_LITERT_ARCH win64)
  ELSE()
    MESSAGE(STATUS "CMAKE_GENERATOR: ${CMAKE_GENERATOR}")
    STRING(FIND "${CMAKE_GENERATOR}" "ARM" IS_ARM)
    IF(IS_ARM GREATER -1)
      SET(EMGU_LITERT_ARCH arm)
    ELSE()
      SET(EMGU_LITERT_ARCH win32)
    ENDIF()
  ENDIF()
ELSEIF(IS_UBUNTU)
  IF(TARGET_ARCH_64)
	IF(TARGET_ARM)
	  SET(EMGU_LITERT_ARCH "ubuntu_arm64")
	ELSE()
	  SET(EMGU_LITERT_ARCH "ubuntu_x64")
	ENDIF()
  ELSE()
    IF(TARGET_ARM)
	  SET(EMGU_LITERT_ARCH "ubuntu_arm")
	ELSE()
      SET(EMGU_LITERT_ARCH "ubuntu_x86")
	ENDIF()
  ENDIF()
ELSEIF(IS_DEBIAN)
  IF(TARGET_ARCH_64)
    SET(EMGU_LITERT_ARCH "debian_arm64")
  ELSE()
    SET(EMGU_LITERT_ARCH "debian_arm")
  ENDIF()
ELSE()
  SET(EMGU_LITERT_ARCH ${CMAKE_SYSTEM_NAME})
ENDIF()

MESSAGE(STATUS "Building for ${EMGU_LITERT_ARCH}")

SET(LIBRARY_OUTPUT_PATH ${CMAKE_SOURCE_DIR}/lib)
IF(WIN32)
  IF ("${EMGU_LITERT_ARCH}" STREQUAL "win64")
      SET(UNMANAGED_LIBRARY_OUTPUT_SUBFOLDER "/runtimes/win-x64/native")
  ELSEIF("${EMGU_LITERT_ARCH}" STREQUAL "arm")
	SET(UNMANAGED_LIBRARY_OUTPUT_SUBFOLDER "/arm")
  ELSEIF("${EMGU_LITERT_ARCH}" STREQUAL "arm64")
	SET(UNMANAGED_LIBRARY_OUTPUT_SUBFOLDER "/arm64")
  ELSE()
    SET(UNMANAGED_LIBRARY_OUTPUT_SUBFOLDER "/x86")
  ENDIF()
ELSEIF()
  SET(UNMANAGED_LIBRARY_OUTPUT_SUBFOLDER "")
ENDIF()

SET(UNMANAGED_LIBRARY_OUTPUT_PATH "${LIBRARY_OUTPUT_PATH}${UNMANAGED_LIBRARY_OUTPUT_SUBFOLDER}")
FILE(MAKE_DIRECTORY ${UNMANAGED_LIBRARY_OUTPUT_PATH})

SET(UNMANAGED_DLL_EXTRA)

MACRO(CHECK_BINARY_EXIST folder patterns property_name second_check)
  SET(${property_name} ON)
  #MESSAGE(STATUS "PATTERNS: ${patterns}")
  #separate_arguments(patterns)
  foreach(pattern ${patterns})
    #MESSAGE(STATUS "PATTERN: ${pattern}")
    FILE(GLOB DLL_LIST "${CMAKE_CURRENT_SOURCE_DIR}/${folder}/${pattern}")
    LIST(LENGTH DLL_LIST DLL_LIST_LENGTH)
    IF(DLL_LIST_LENGTH GREATER 0)
      LIST(APPEND UNMANAGED_DLL_EXTRA ${DLL_LIST})
      MESSAGE(STATUS "Including the following files in package: ${DLL_LIST}")
      INSTALL(
        FILES
        ${DLL_LIST}
        DESTINATION ${folder}
        COMPONENT emgulitert_binary
        )
      #SET(${property_name} ON)
    ELSE()
      SET(${property_name} ${second_check})
    ENDIF()
    #ENDIF()
    #MESSAGE(STATUS "Property - ${property_name}: ${${property_name}}")
  endforeach()
  IF(${${property_name}})
    MESSAGE(STATUS "${property_name}: ${${property_name}}")
  ENDIF()
ENDMACRO()


# iOS: the dynamic frameworks built by platforms/ios/bazel_build_xcframework (LiteRT's runtime, and
# tfliteextern linked to it).
IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/ios/tfliteextern.xcframework" AND EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/ios/LiteRt.xcframework")
  SET(HAVE_IOS_LITE ON)
  MESSAGE(STATUS "HAVE_IOS_LITE: ${HAVE_IOS_LITE}")
  INSTALL(
    DIRECTORY
    "${CMAKE_CURRENT_SOURCE_DIR}/lib/ios/LiteRt.xcframework"
    "${CMAKE_CURRENT_SOURCE_DIR}/lib/ios/tfliteextern.xcframework"
    DESTINATION lib/ios
    COMPONENT emgulitert_binary
    )
ELSE()
  SET(HAVE_IOS_LITE OFF)
ENDIF()

# Mac Catalyst loads the macOS libtfliteextern.dylib and libLiteRt.dylib (Emgu.LiteRT.Runtime/Maui/Mac); since 2026-11-09
# it has no build of its own.
CHECK_BINARY_EXIST("lib/runtimes/osx/native" "libtfliteextern.dylib" HAVE_MAC_CATALYST_TFLITEEXTERN OFF)
CHECK_BINARY_EXIST("lib/runtimes/osx/native" "libLiteRt.dylib" HAVE_MAC_CATALYST_LITERT OFF)
IF (HAVE_MAC_CATALYST_TFLITEEXTERN AND HAVE_MAC_CATALYST_LITERT)
  SET(HAVE_MAC_CATALYST_LITE ON)
  MESSAGE(STATUS "HAVE_MAC_CATALYST_LITE: ${HAVE_MAC_CATALYST_LITE}")
ELSE()
  SET(HAVE_MAC_CATALYST_LITE OFF)
ENDIF()
CHECK_BINARY_EXIST("lib/Build/Emgu.LiteRT.runtime.maui.macos/AnyCPU/Release/net${DOTNET_VERSION_MAJOR}.0-maccatalyst${IOS_TFM_VERSION}" "Emgu.LiteRT.runtime.maui.macos.dll" HAVE_MAUI_MAC_LITE ${HAVE_MAC_CATALYST_LITE})


CHECK_BINARY_EXIST("lib/runtimes/osx/native" "libtfliteextern.dylib" HAVE_OSX_LITE OFF)
CHECK_BINARY_EXIST("lib/runtimes/linux-x64/native" "libtfliteextern.so" HAVE_LINUX_X86_64_LITE OFF)
CHECK_BINARY_EXIST("lib/runtimes/ubuntu-x64/native" "libtfliteextern.so" HAVE_UBUNTU_X86_64_LITE OFF)
CHECK_BINARY_EXIST("lib/runtimes/ubuntu-arm64/native" "libtfliteextern.so" HAVE_UBUNTU_ARM64_LITE OFF)
CHECK_BINARY_EXIST("lib/runtimes/linux-arm/native" "libtfliteextern.so" HAVE_LINUX_ARM_LITE OFF)
CHECK_BINARY_EXIST("lib/runtimes/linux-arm64/native" "libtfliteextern.so" HAVE_LINUX_ARM64_LITE OFF)
# WebAssembly: the static library platforms/emscripten/cmake_build_litert builds, for Blazor WebAssembly apps.
CHECK_BINARY_EXIST("lib/runtimes/browser-wasm/native" "tfliteextern.a" HAVE_WEBASSEMBLY_LITE OFF)
CHECK_BINARY_EXIST("lib/android/arm64-v8a" "libtfliteextern.so" HAVE_ANDROID_ARM64_V8A_LITE OFF)
CHECK_BINARY_EXIST("lib/android/armeabi-v7a" "libtfliteextern.so" HAVE_ANDROID_ARMEABI_V7A_LITE OFF)
CHECK_BINARY_EXIST("lib/android/x86" "libtfliteextern.so" HAVE_ANDROID_X86_LITE OFF)
CHECK_BINARY_EXIST("lib/android/x86_64" "libtfliteextern.so" HAVE_ANDROID_X86_64_LITE OFF)

IF (IS_DEBIAN)
  SET(NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM "linux-arm")
  STRING(TOLOWER "${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM}" NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM)
  SET(NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64 "linux-arm64")
  STRING(TOLOWER "${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64}" NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64)
ELSE()
  IF(HAVE_LINUX_ARM_LITE)
    SET(NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM "linux-arm")
    STRING(TOLOWER "${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM}" NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM)
  ENDIF()
  IF(HAVE_LINUX_ARM64_LITE)
    SET(NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64 "linux-arm64")
    STRING(TOLOWER "${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64}" NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64)
  ENDIF()
ENDIF()

# The Linux nuget package ids carry the distro version, as Emgu CV's do: Emgu.LiteRT.runtime.ubuntu-<version>-<arch>
# and Emgu.LiteRT.runtime.debian-<release>-<arch>; the folders inside the packages don't. The native build scripts
# record the version next to the binaries (ubuntu_version.txt, debian_version.txt), so another machine can package
# them. Without that file, the version of this machine is used when it runs that distro.
FUNCTION(EMGU_READ_DISTRO_VERSION version_file host_is_distro lsb_release_flag result)
  SET(_version "")
  IF(EXISTS "${version_file}")
    FILE(STRINGS "${version_file}" _version LIMIT_COUNT 1)
  ELSEIF(${host_is_distro} AND LSB_RELEASE_EXEC)
    EXECUTE_PROCESS(COMMAND ${LSB_RELEASE_EXEC} ${lsb_release_flag} OUTPUT_VARIABLE _version OUTPUT_STRIP_TRAILING_WHITESPACE)
  ENDIF()
  STRING(STRIP "${_version}" _version)
  STRING(TOLOWER "${_version}" _version)
  SET(${result} "${_version}" PARENT_SCOPE)
ENDFUNCTION()

# One Ubuntu package, named after the architecture it holds (x64 if both folders exist).
IF(HAVE_UBUNTU_X86_64_LITE OR NOT HAVE_UBUNTU_ARM64_LITE)
  SET(UBUNTU_LITE_ARCH "x64")
ELSE()
  SET(UBUNTU_LITE_ARCH "arm64")
ENDIF()
EMGU_READ_DISTRO_VERSION("${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/ubuntu-${UBUNTU_LITE_ARCH}/native/ubuntu_version.txt" IS_UBUNTU "-rs" UBUNTU_LITE_VERSION)
# Emgu.TF.Lite.runtime.ubuntu.<version>-<arch> keeps the RID-style dot (ubuntu.26.04-x64) of the Emgu TF Lite runtime
# packages already on nuget.org (Emgu.TF.Lite.runtime.ubuntu.24.04-x64), so new versions continue them.
IF(UBUNTU_LITE_VERSION)
  SET(NUGET_NATIVE_PLATFORM_ID_UBUNTU "ubuntu-${UBUNTU_LITE_VERSION}-${UBUNTU_LITE_ARCH}")
  SET(NUGET_NATIVE_PLATFORM_ID_UBUNTU_TFLITE "ubuntu.${UBUNTU_LITE_VERSION}-${UBUNTU_LITE_ARCH}")
ELSE()
  SET(NUGET_NATIVE_PLATFORM_ID_UBUNTU "ubuntu-${UBUNTU_LITE_ARCH}")
  SET(NUGET_NATIVE_PLATFORM_ID_UBUNTU_TFLITE "ubuntu-${UBUNTU_LITE_ARCH}")
  IF(HAVE_UBUNTU_X86_64_LITE OR HAVE_UBUNTU_ARM64_LITE)
    MESSAGE(WARNING "lib/runtimes/ubuntu-${UBUNTU_LITE_ARCH}/native/ubuntu_version.txt not found: the Ubuntu nuget package ids carry no Ubuntu version. Rebuild the native libraries with platforms/ubuntu/<version>/bazel_build_litert.")
  ENDIF()
ENDIF()
MESSAGE(STATUS "NUGET_NATIVE_PLATFORM_ID_UBUNTU: ${NUGET_NATIVE_PLATFORM_ID_UBUNTU}")

FOREACH(DEBIAN_LITE_ARCH "arm" "arm64")
  EMGU_READ_DISTRO_VERSION("${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/linux-${DEBIAN_LITE_ARCH}/native/debian_version.txt" IS_DEBIAN "-cs" DEBIAN_LITE_VERSION)
  STRING(TOUPPER "${DEBIAN_LITE_ARCH}" DEBIAN_LITE_ARCH_UPPER)
  IF(DEBIAN_LITE_VERSION)
    SET(EMGU_LITERT_DEBIAN_ID_${DEBIAN_LITE_ARCH_UPPER} "debian-${DEBIAN_LITE_VERSION}-${DEBIAN_LITE_ARCH}")
  ELSE()
    SET(EMGU_LITERT_DEBIAN_ID_${DEBIAN_LITE_ARCH_UPPER} "debian-${DEBIAN_LITE_ARCH}")
    IF(HAVE_LINUX_${DEBIAN_LITE_ARCH_UPPER}_LITE)
      MESSAGE(WARNING "lib/runtimes/linux-${DEBIAN_LITE_ARCH}/native/debian_version.txt not found: the Debian ${DEBIAN_LITE_ARCH} nuget package ids carry no Debian release. Rebuild the native libraries with platforms/debian/<release>/bazel_build_litert.")
    ENDIF()
  ENDIF()
ENDFOREACH()
MESSAGE(STATUS "EMGU_LITERT_DEBIAN_ID_ARM64: ${EMGU_LITERT_DEBIAN_ID_ARM64}")

SET(HAVE_LINUX_LITE OFF)
IF(HAVE_LINUX_X86_64_LITE OR HAVE_LINUX_ARM_LITE OR HAVE_LINUX_ARM64_LITE)
  SET(HAVE_LINUX_LITE ON)
  MESSAGE(STATUS "HAVE_LINUX_LITE: ${HAVE_LINUX_LITE}")
ENDIF()

SET(HAVE_ANDROID_LITE OFF)
#IF(HAVE_ANDROID_ARM64_V8A_LITE OR HAVE_ANDROID_ARMEABI_LITE OR HAVE_ANDROID_ARMEABI_V7A_LITE OR HAVE_ANDROID_X86_LITE OR HAVE_ANDROID_X86_64_LITE)
IF(HAVE_ANDROID_ARM64_V8A_LITE OR HAVE_ANDROID_ARMEABI_V7A_LITE OR HAVE_ANDROID_X86_LITE OR HAVE_ANDROID_X86_64_LITE)
  SET(HAVE_ANDROID_LITE ON) 
ENDIF()
IF(HAVE_ANDROID_LITE)
  MESSAGE(STATUS "HAVE_ANDROID_LITE: ${HAVE_ANDROID_LITE}")
ENDIF()

CHECK_BINARY_EXIST("lib/runtimes/win-x86/native" "tfliteextern.dll" HAVE_WINDESKTOP_X86_LITE OFF)
CHECK_BINARY_EXIST("lib/runtimes/win-x64/native" "tfliteextern.dll" HAVE_WINDESKTOP_X64_LITE OFF)

SET(HAVE_WINDESKTOP_LITE OFF)

IF (HAVE_WINDESKTOP_X86_LITE OR HAVE_WINDESKTOP_X64_LITE)
  SET(HAVE_WINDESKTOP_LITE ON) 
  MESSAGE(STATUS "HAVE_WINDESKTOP_LITE: ${HAVE_WINDESKTOP_LITE}")  
  SET(WINDESKTOP_LITE_LABEL "-windesktop")
ELSEIF(HAVE_WINDESKTOP_X86_LITE)
    SET(WINDESKTOP_LITE_LABEL "-windesktop_x86")
ELSEIF(HAVE_WINDESKTOP_X64_LITE)	
    SET(WINDESKTOP_LITE_LABEL "-windesktop_x64")
ENDIF()   
  
# Ubuntu's build script records the tflite_with_xnnpack
# define next to libtfliteextern.so.
SET(UBUNTU_LITE_LABEL "")
SET(EMGU_TF_LITE_UBUNTU_XNNPACK_DEFAULT OFF)
IF(HAVE_UBUNTU_X86_64_LITE OR HAVE_UBUNTU_ARM64_LITE)
  SET(UBUNTU_LITE_LABEL "-ubuntu")
  FOREACH(UBUNTU_LITE_FOLDER "ubuntu-x64" "ubuntu-arm64")
    SET(UBUNTU_XNNPACK_MARKER "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/${UBUNTU_LITE_FOLDER}/native/tflite_with_xnnpack.txt")
    IF(EXISTS "${UBUNTU_XNNPACK_MARKER}")
      FILE(READ "${UBUNTU_XNNPACK_MARKER}" TFLITE_WITH_XNNPACK_VALUE)
      STRING(STRIP "${TFLITE_WITH_XNNPACK_VALUE}" TFLITE_WITH_XNNPACK_VALUE)
      STRING(TOLOWER "${TFLITE_WITH_XNNPACK_VALUE}" TFLITE_WITH_XNNPACK_VALUE)
      IF("${TFLITE_WITH_XNNPACK_VALUE}" STREQUAL "true")
        SET(EMGU_TF_LITE_UBUNTU_XNNPACK_DEFAULT ON)
      ENDIF()
    ENDIF()
  ENDFOREACH()
ENDIF()
OPTION(EMGU_TF_LITE_UBUNTU_XNNPACK "The Ubuntu libtfliteextern.so is built with tflite_with_xnnpack=true" ${EMGU_TF_LITE_UBUNTU_XNNPACK_DEFAULT})
MESSAGE(STATUS "EMGU_TF_LITE_UBUNTU_XNNPACK: ${EMGU_TF_LITE_UBUNTU_XNNPACK}")

IF((HAVE_UBUNTU_X86_64_LITE OR HAVE_UBUNTU_ARM64_LITE) AND EMGU_TF_LITE_UBUNTU_XNNPACK)
  SET(UBUNTU_LITE_LABEL "${UBUNTU_LITE_LABEL}_xnn")
ENDIF()

SET(IOS_LITE_LABEL "")
IF(HAVE_IOS_LITE)
  #MESSAGE(STATUS "HAVE_IOS_LITE: ${HAVE_IOS_LITE}")
  SET(IOS_LITE_LABEL "-ios")
ENDIF()

SET(OSX_LITE_LABEL "")
IF(HAVE_OSX_LITE)
  #MESSAGE(STATUS "HAVE_OSX_LITE: ${HAVE_OSX_LITE}")
  SET(OSX_LITE_LABEL "-macos")
ENDIF()

SET(ANDROID_LITE_LABEL "")
IF(HAVE_ANDROID_ARM64_V8A_LITE)
  SET(ANDROID_LITE_LABEL "${ANDROID_LITE_LABEL}-arm64-v8a")
ENDIF()
#IF(HAVE_ANDROID_ARMEABI_LITE)
#  SET(ANDROID_LITE_LABEL "${ANDROID_LITE_LABEL}-armeabi")
#ENDIF()
IF(HAVE_ANDROID_ARMEABI_V7A_LITE)	
  SET(ANDROID_LITE_LABEL "${ANDROID_LITE_LABEL}-armeabi-v7a")
ENDIF()
IF(HAVE_ANDROID_X86_LITE)
  SET(ANDROID_LITE_LABEL "${ANDROID_LITE_LABEL}-x86")
ENDIF()
IF(HAVE_ANDROID_X86_64_LITE)
  SET(ANDROID_LITE_LABEL "${ANDROID_LITE_LABEL}-x86_64")
ENDIF()

CHECK_BINARY_EXIST("bin" "Emgu.TF.Runtime.*" HAVE_PREBUILD_EMGU_TF_WORLD OFF)

#IF("${ANDROID_LITE_LABEL}" STREQUAL "-arm64-v8a-armeabi-armeabi-v7a-x86-x86_64")
IF("${ANDROID_LITE_LABEL}" STREQUAL "-arm64-v8a-armeabi-v7a-x86-x86_64")
  SET(ANDROID_LITE_LABEL "-android")
ELSEIF(NOT ("${ANDROID_LITE_LABEL}" STREQUAL ""))
  SET(ANDROID_LITE_LABEL "-android${ANDROID_LITE_LABEL}")
ENDIF()

SET(HAVE_LITE_BUILD OFF)
IF(HAVE_ANDROID_LITE OR HAVE_IOS_LITE OR HAVE_OSX_LITE OR HAVE_MAC_CATALYST_LITE OR HAVE_WINDESKTOP_LITE OR HAVE_LINUX_LITE OR HAVE_UBUNTU_X86_64_LITE OR HAVE_UBUNTU_ARM64_LITE)
  SET(HAVE_LITE_BUILD ON)
  MESSAGE(STATUS "Have Tensorflow Lite build: ${HAVE_LITE_BUILD}")
ENDIF()

if ("${LICENSE_TYPE}" STREQUAL "Commercial")
  SET(LICENSE_LABEL "-cr")
ELSE()
  SET(LICENSE_LABEL "")
ENDIF()
	
# ----------------------------------------------------------------------------
#  Setup Package information
# ----------------------------------------------------------------------------
SET(PACKAGE "${PROJECT_NAME}")
SET(GITHUB_REPO_URL "https://github.com/emgucv/emgu_litert")
SET(CPACK_PACKAGE_CONTACT "Emgu support <support@emgu.com>")
SET(PACKAGE_BUGREPORT "${CPACK_PACKAGE_CONTACT}")
SET(PACKAGE_NAME "${PROJECT_NAME}")

SET(CPACK_PACKAGE_DESCRIPTION_SUMMARY "Emgu LiteRT is a cross platform .Net wrapper to the Google LiteRT library.")
SET(LITE_BUILD_LABEL "")
IF(HAVE_LITE_BUILD)
  SET(LITE_BUILD_LABEL "${IOS_LITE_LABEL}${ANDROID_LITE_LABEL}${WINDESKTOP_LITE_LABEL}${OSX_LITE_LABEL}")
  IF(("${LITE_BUILD_LABEL}" STREQUAL "-ios-android-windesktop-macos") OR ("${LITE_BUILD_LABEL}" STREQUAL "-ios-android-windesktop_xnn-macos"))
    SET(LITE_BUILD_LABEL "-pro")
  ELSE()
    # The pro package also bundles the Ubuntu binary, so the Ubuntu label only goes on the others.
    SET(LITE_BUILD_LABEL "${LITE_BUILD_LABEL}${UBUNTU_LITE_LABEL}")
  ENDIF()
ENDIF()

SET(CPACK_PACKAGE_NAME "emgulitert${LITE_BUILD_LABEL}")

#SET(CPACK_PACKAGE_NAME "${PACKAGE_NAME}")

SET(CPACK_PACKAGE_VENDOR "Emgu Corporation")
SET(CPACK_PACKAGE_VERSION_MAJOR ${LITERT_VERSION_MAJOR})
SET(CPACK_PACKAGE_VERSION_MINOR ${LITERT_VERSION_MINOR})
SET(CPACK_PACKAGE_VERSION_PATCH ${LITERT_VERSION_PATCH})
SET(CPACK_PACKAGE_VERSION "${CPACK_PACKAGE_VERSION_MAJOR}.${CPACK_PACKAGE_VERSION_MINOR}.${CPACK_PACKAGE_VERSION_PATCH}.${EMGU_LITERT_GITVERSION}")
#MESSAGE(STATUS "CPACK_PACKAGE_VERSION: ${CPACK_PACKAGE_VERSION}")

SET(CPACK_PACKAGE_FILE_NAME "lib${CPACK_PACKAGE_NAME}-${CPACK_PACKAGE_VERSION}${LICENSE_LABEL}")

MESSAGE(STATUS "CPACK_PACKAGE_FILE_NAME is ${CPACK_PACKAGE_FILE_NAME}")
FILE(WRITE "emgutf.version.txt" "${CPACK_PACKAGE_VERSION}${LICENSE_LABEL}")

#SET(CPACK_PACKAGE_DEPENDENCY_VERSION "${CPACK_PACKAGE_VERSION_MAJOR}.${CPACK_PACKAGE_VERSION_MINOR}.${CPACK_PACKAGE_VERSION_PATCH}.*")
SET(CPACK_PACKAGE_DEPENDENCY_VERSION "${CPACK_PACKAGE_VERSION}")

# Emgu.TF.Lite (the TFLite Interpreter API), Emgu.TF.Lite.Models, Emgu.TF.Lite.ImageIO and Emgu.TF.Lite.runtime.* (tfliteextern) are
# versioned with the TFLite version - TensorFlow's TF_VERSION - instead of LiteRT's. Each native build records it in a
# tflite_version.txt next to its libraries (the Bazel build scripts from the TensorFlow source Bazel built against,
# litertextern/tfliteextern/CMakeLists.txt from the one LiteRT's CMake downloads). Without any, fall back to LiteRT's.
FILE(GLOB EMGU_TFLITE_VERSION_MARKERS
  "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/*/native/tflite_version.txt"
  "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/*/native/*/tflite_version.txt"
  "${CMAKE_CURRENT_SOURCE_DIR}/lib/android/*/tflite_version.txt"
  "${CMAKE_CURRENT_SOURCE_DIR}/lib/ios/tflite_version.txt")
SET(EMGU_TFLITE_VERSION "")
SET(EMGU_TFLITE_VERSIONS_FOUND "")
FOREACH(EMGU_TFLITE_VERSION_MARKER ${EMGU_TFLITE_VERSION_MARKERS})
  # Reconfigure when a native rebuild changes the marker.
  SET_PROPERTY(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${EMGU_TFLITE_VERSION_MARKER}")
  FILE(STRINGS "${EMGU_TFLITE_VERSION_MARKER}" EMGU_TFLITE_MARKER_VERSION REGEX "^[0-9]+\\.[0-9]+\\.[0-9]+" LIMIT_COUNT 1)
  STRING(STRIP "${EMGU_TFLITE_MARKER_VERSION}" EMGU_TFLITE_MARKER_VERSION)
  IF(EMGU_TFLITE_MARKER_VERSION)
    LIST(APPEND EMGU_TFLITE_VERSIONS_FOUND "${EMGU_TFLITE_MARKER_VERSION}")
    IF(EMGU_TFLITE_VERSION STREQUAL "" OR EMGU_TFLITE_MARKER_VERSION VERSION_GREATER EMGU_TFLITE_VERSION)
      SET(EMGU_TFLITE_VERSION "${EMGU_TFLITE_MARKER_VERSION}")
    ENDIF()
  ENDIF()
ENDFOREACH()
LIST(REMOVE_DUPLICATES EMGU_TFLITE_VERSIONS_FOUND)
LIST(LENGTH EMGU_TFLITE_VERSIONS_FOUND EMGU_TFLITE_VERSION_COUNT)
IF(EMGU_TFLITE_VERSION_COUNT GREATER 1)
  MESSAGE(WARNING "The native builds in lib/ report different TFLite versions (${EMGU_TFLITE_VERSIONS_FOUND}; see their tflite_version.txt), using ${EMGU_TFLITE_VERSION} for the TFLite-versioned packages (Emgu.TF.Lite*)")
ENDIF()
IF(EMGU_TFLITE_VERSION STREQUAL "")
  SET(EMGU_TFLITE_VERSION "${CPACK_PACKAGE_VERSION_MAJOR}.${CPACK_PACKAGE_VERSION_MINOR}.${CPACK_PACKAGE_VERSION_PATCH}")
  MESSAGE(STATUS "No tflite_version.txt found in lib/; the TFLite-versioned packages use the LiteRT version")
ENDIF()
SET(EMGU_TFLITE_PACKAGE_VERSION "${EMGU_TFLITE_VERSION}.${EMGU_LITERT_GITVERSION}")
MESSAGE(STATUS "Emgu.TF.Lite* package version (TFLite ${EMGU_TFLITE_VERSION}): ${EMGU_TFLITE_PACKAGE_VERSION}")

# What each family of packages is based on, for their README.md and release notes: the LiteRT-LM, LiteRT or TensorFlow Lite version it
# is numbered with. All of them link to the documentation and release note of one Emgu LiteRT release, named after LiteRT's version;
# these are not Emgu TF's addresses (wiki/files/emgutf, Emgu_TF_Version_History).
SET(EMGU_LITERT_LM_BASED_ON "based on the ${LITERT_LM_VERSION} release of Emgu LiteRT LM")
SET(EMGU_LITERT_BASED_ON "based on the ${LITERT_VERSION} release of Emgu LiteRT")
SET(EMGU_TFLITE_BASED_ON "based on the ${EMGU_TFLITE_VERSION} version of Emgu TF Lite")
SET(EMGU_LITERT_DOCUMENT_URL "${NUGET_EMGU_URL}/wiki/files/emgulitert/${LITERT_VERSION}/document/index.html")
SET(EMGU_LITERT_RELEASE_NOTE_URL "${NUGET_EMGU_URL}/wiki/index.php/Emgu_LiteRT_Version_History#Emgu.LiteRT-${LITERT_VERSION}")

SET(CPACK_RESOURCE_FILE_LICENSE "${CMAKE_CURRENT_SOURCE_DIR}/${LICENSE_FILE_NAME}")

IF (WIN32 OR APPLE)
  SET(CPACK_PACKAGE_CLI_FOLDER bin)
ELSE ()
  SET(CPACK_PACKAGE_CLI_FOLDER lib/cli/${PACKAGE_NAME}-${CPACK_PACKAGE_VERSION_MAJOR}.${CPACK_PACKAGE_VERSION_MINOR})
ENDIF()


SET(CMAKE_RUNTIME_OUTPUT_DIRECTORY "${LIBRARY_OUTPUT_PATH}" )
SET(CMAKE_RUNTIME_OUTPUT_DIRECTORY_RELEASE "${CMAKE_RUNTIME_OUTPUT_DIRECTORY}")
SET(CMAKE_RUNTIME_OUTPUT_DIRECTORY_DEBUG "${CMAKE_RUNTIME_OUTPUT_DIRECTORY}")

# ----------------------------------------------------------------------------
#  Generate required common assembly file for Emgu TF project
# ----------------------------------------------------------------------------
INCLUDE(Today)
TODAY() #set the variable CURRENT_YEAR

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/CommonAssemblyInfo.cs.in ${CMAKE_CURRENT_SOURCE_DIR}/CommonAssemblyInfo.cs)

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Directory.Build.props)

SET (EMGU_LITERT_LICENSE_FILE "${LICENSE_FILE_NAME}.txt")
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/${LICENSE_FILE_NAME} ${CMAKE_CURRENT_SOURCE_DIR}/${EMGU_LITERT_LICENSE_FILE} COPYONLY)

# ----------------------------------------------------------------------------
#  Generate xamarin component configuration file
# ----------------------------------------------------------------------------
#CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/component.yaml.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/xamarin/emgutf_v1/component/component.yaml)

SET(EMGU_WINDOWS_MSVCRT_X86_NUGET_ID "Emgu.runtime.windows.msvc.rt.x86")
SET(EMGU_WINDOWS_MSVCRT_X64_NUGET_ID "Emgu.runtime.windows.msvc.rt.x64")

#IF(EMGU_SIGN_FOUND AND WIN32)
#  file(TO_NATIVE_PATH ${EMGU_SIGN_EXECUTABLE} EMGU_SIGN_EXECUTABLE_NATIVE_PATH)
#  file(TO_NATIVE_PATH ${SIGNTOOL_EXECUTABLE} SIGNTOOL_EXECUTABLE_NATIVE_PATH)
#ENDIF()

#IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
#  file(TO_NATIVE_PATH ${EMGU_NUGET_SIGN_EXECUTABLE} EMGU_NUGET_SIGN_EXECUTABLE_NATIVE_PATH)
#  file(TO_NATIVE_PATH ${NUGET_EXECUTABLE} NUGET_EXECUTABLE_NATIVE_PATH)
#ENDIF()


SET(EMGU_LITERT_MAUI_DOTNET_VERSION "net${DOTNET_VERSION_MAJOR}.0")
# The Microsoft.Maui.Controls version the MAUI projects use (their generated Directory.Build.props, and the packages' dependency).
# Emgu CV 5.1's MAUI runtime packages depend on Microsoft.Maui.Controls 11.0.10, so .NET 11 uses that (11.0.0 is a package downgrade, NU1605).
SET(EMGU_LITERT_MAUI_VERSION "${DOTNET_VERSION_MAJOR}.0.0")
if ("${DOTNET_VERSION_MAJOR}" STREQUAL "10")
	SET(EMGU_LITERT_MAUI_VERSION "10.0.11")
	SET(MAUI_VERSION_MSBUILD "<MauiVersion>10.0.11</MauiVersion>")
    #message(STATUS "Using .NET 10")
elseif ("${DOTNET_VERSION_MAJOR}" STREQUAL "11")
	SET(EMGU_LITERT_MAUI_VERSION "11.0.10")
	SET(MAUI_VERSION_MSBUILD "<MauiVersion>11.0.10</MauiVersion>")
endif()

SET(EMGU_LITERT_MAUI_ANDROID_SRC_FOLDER "${EMGU_LITERT_MAUI_DOTNET_VERSION}-android")
SET(EMGU_LITERT_MAUI_IOS_SRC_FOLDER "${EMGU_LITERT_MAUI_DOTNET_VERSION}-ios")
#SET(EMGU_LITERT_MAUI_MACOS_SRC_FOLDER "${EMGU_LITERT_MAUI_DOTNET_VERSION}-maccatalyst")
SET(EMGU_LITERT_MAUI_WINDOWS_SRC_FOLDER "${EMGU_LITERT_MAUI_DOTNET_VERSION}-windows10.0.19041.0")

SET(EMGU_LITERT_MAUI_ANDROID_DST_FOLDER "${EMGU_LITERT_MAUI_DOTNET_VERSION}-android34.0")
SET(EMGU_LITERT_MAUI_IOS_DST_FOLDER "${EMGU_LITERT_MAUI_DOTNET_VERSION}-ios17.2")
#SET(EMGU_LITERT_MAUI_MACOS_DST_FOLDER "${EMGUCV_MAUI_DOTNET_VERSION}-maccatalyst16.1")
SET(EMGU_LITERT_MAUI_WINDOWS_DST_FOLDER "${EMGU_LITERT_MAUI_DOTNET_VERSION}-windows10.0.19041.0")



  # Emgu.LiteRT.Util, Emgu.TF.Lite and Emgu.LiteRT each produce their own nuget package
  # (EMGU_LITERT_NUGET_ID is still the root every other package id derives from, for Models and
  # the native runtime.* packages). Emgu.TF.Lite depends on Emgu.LiteRT.Util (its
  # UnmanagedObject-derived types need it to compile); Emgu.LiteRT also depends on
  # Emgu.LiteRT.Util for the same reason, but has no code dependency on Emgu.TF.Lite -
  # the two were only ever bundled together for packaging convenience, not because one needs
  # the other.
  SET(EMGU_LITERT_NUGET_ID "Emgu.LiteRT")
  SET(EMGU_LITERT_NUGET_TITLE "Emgu LiteRT")

  # Emgu.LiteRT.LM/: the wrapper of LiteRT-LM's C API (liblitert-lm), its own managed package id,
  # depending on Emgu.LiteRT.Util only.
  SET(EMGU_LITERT_LM_NUGET_ID "${EMGU_LITERT_NUGET_ID}.LM")
  SET(EMGU_LITERT_LM_NUGET_TITLE "${EMGU_LITERT_NUGET_TITLE} LM")
  # Emgu.LiteRT.LM.Models/: ready-to-use language models (download + chat) on top of Emgu.LiteRT.LM.
  SET(EMGU_LITERT_LM_MODELS_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.Models")
  SET(EMGU_LITERT_LM_MODELS_NUGET_TITLE "${EMGU_LITERT_LM_NUGET_TITLE} Models")
  # Emgu.LiteRT.LM.Extensions.AI/: Microsoft.Extensions.AI IChatClient for the Emgu.LiteRT.LM.Models language models.
  SET(EMGU_LITERT_LM_EXTENSIONS_AI_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.Extensions.AI")
  SET(EMGU_LITERT_LM_EXTENSIONS_AI_NUGET_TITLE "${EMGU_LITERT_LM_NUGET_TITLE} Extensions AI")
  # Emgu.LiteRT.LM.Server/: an OpenAI-compatible HTTP server for any IChatClient (the Mac's model, served to phones).
  SET(EMGU_LITERT_LM_SERVER_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.Server")
  SET(EMGU_LITERT_LM_SERVER_NUGET_TITLE "${EMGU_LITERT_LM_NUGET_TITLE} Server")
  # Emgu.LiteRT.LM.Agents/: ready-made tools for chat agents (Microsoft.Extensions.AI functions), for any IChatClient.
  SET(EMGU_LITERT_LM_AGENTS_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.Agents")
  SET(EMGU_LITERT_LM_AGENTS_NUGET_TITLE "${EMGU_LITERT_LM_NUGET_TITLE} Agents")
  # Emgu.LiteRT.LM.Agents.CV/: ready-made visual agents on the Emgu.LiteRT.Models.CV detectors (kept out of Emgu.LiteRT.LM.Agents so that package
  # needs neither Emgu CV nor LiteRT).
  SET(EMGU_LITERT_LM_AGENTS_CV_NUGET_ID "${EMGU_LITERT_LM_AGENTS_NUGET_ID}.CV")
  SET(EMGU_LITERT_LM_AGENTS_CV_NUGET_TITLE "${EMGU_LITERT_LM_AGENTS_NUGET_TITLE} CV")
  # Emgu.LiteRT.LM.Agents.Mcp/: Model Context Protocol tool servers for chat agents (kept out of Emgu.LiteRT.LM.Agents so that package doesn't
  # depend on the MCP SDK).
  SET(EMGU_LITERT_LM_AGENTS_MCP_NUGET_ID "${EMGU_LITERT_LM_AGENTS_NUGET_ID}.Mcp")
  SET(EMGU_LITERT_LM_AGENTS_MCP_NUGET_TITLE "${EMGU_LITERT_LM_AGENTS_NUGET_TITLE} MCP")
  # Emgu.LiteRT.LM.Agents.Documents/: reading documents and ranking their saved passages (kept out of Emgu.LiteRT.LM.Agents so that package
  # doesn't depend on PdfPig).
  SET(EMGU_LITERT_LM_AGENTS_DOCUMENTS_NUGET_ID "${EMGU_LITERT_LM_AGENTS_NUGET_ID}.Documents")
  SET(EMGU_LITERT_LM_AGENTS_DOCUMENTS_NUGET_TITLE "${EMGU_LITERT_LM_AGENTS_NUGET_TITLE} Documents")
  # Emgu.LiteRT.LM.Chat/: the conversation logic of a chat (no UI) over any IChatClient - messages, streaming,
  # context window management.
  SET(EMGU_LITERT_LM_CHAT_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.Chat")
  SET(EMGU_LITERT_LM_CHAT_NUGET_TITLE "${EMGU_LITERT_LM_NUGET_TITLE} Chat")
  # Emgu.LiteRT.LM.Chat.Sqlite/: saved chats for Emgu.LiteRT.LM.Chat in a SQLite database.
  SET(EMGU_LITERT_LM_CHAT_SQLITE_NUGET_ID "${EMGU_LITERT_LM_CHAT_NUGET_ID}.Sqlite")
  SET(EMGU_LITERT_LM_CHAT_SQLITE_NUGET_TITLE "${EMGU_LITERT_LM_CHAT_NUGET_TITLE} SQLite")
  # Emgu.LiteRT.LM.Maui/: a MAUI chat control (XAML templates) on top of Emgu.LiteRT.LM.Chat.
  SET(EMGU_LITERT_LM_MAUI_CONTROL_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.Maui")
  SET(EMGU_LITERT_LM_MAUI_CONTROL_NUGET_TITLE "${EMGU_LITERT_LM_NUGET_TITLE} MAUI")
  # Emgu.LiteRT.LM.Maui.Documents/: ChatPage's document questions (kept out of Emgu.LiteRT.LM.Maui so that package doesn't
  # depend on Emgu.LiteRT.LM.Agents.Documents and PdfPig).
  SET(EMGU_LITERT_LM_MAUI_DOCUMENTS_NUGET_ID "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_ID}.Documents")
  SET(EMGU_LITERT_LM_MAUI_DOCUMENTS_NUGET_TITLE "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_TITLE} Documents")
  # Emgu.LiteRT.LM.Maui.Mcp/: ChatPage's tool servers (kept out of Emgu.LiteRT.LM.Maui so that package doesn't depend on
  # Emgu.LiteRT.LM.Agents.Mcp and the MCP SDK).
  SET(EMGU_LITERT_LM_MAUI_MCP_NUGET_ID "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_ID}.Mcp")
  SET(EMGU_LITERT_LM_MAUI_MCP_NUGET_TITLE "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_TITLE} MCP")
  # Emgu.LiteRT.LM.Maui.OpenAI/: ChatPage's model on the user's own server (kept out of Emgu.LiteRT.LM.Maui so that package
  # doesn't depend on Microsoft.Extensions.AI.OpenAI and the OpenAI SDK).
  SET(EMGU_LITERT_LM_MAUI_OPENAI_NUGET_ID "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_ID}.OpenAI")
  SET(EMGU_LITERT_LM_MAUI_OPENAI_NUGET_TITLE "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_TITLE} OpenAI")
  # Emgu.LiteRT.LM.Maui.Claude/: ChatPage's Claude models through the Claude API (kept out of Emgu.LiteRT.LM.Maui so that
  # package doesn't depend on Anthropic's SDK).
  SET(EMGU_LITERT_LM_MAUI_CLAUDE_NUGET_ID "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_ID}.Claude")
  SET(EMGU_LITERT_LM_MAUI_CLAUDE_NUGET_TITLE "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_TITLE} Claude")
  # Emgu.LiteRT.LM.Maui.Apple/: ChatPage's Apple Intelligence (kept out of Emgu.LiteRT.LM.Maui so that package doesn't depend
  # on Microsoft.Maui.Essentials.AI, a preview package).
  SET(EMGU_LITERT_LM_MAUI_APPLE_NUGET_ID "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_ID}.Apple")
  SET(EMGU_LITERT_LM_MAUI_APPLE_NUGET_TITLE "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_TITLE} Apple")
  # Emgu.LiteRT.LM.Maui.Images/: ChatPage's pictures drawn with Z-Image-Turbo (kept out of Emgu.LiteRT.LM.Maui so that
  # package doesn't depend on Emgu.LiteRT.Models).
  SET(EMGU_LITERT_LM_MAUI_IMAGES_NUGET_ID "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_ID}.Images")
  SET(EMGU_LITERT_LM_MAUI_IMAGES_NUGET_TITLE "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_TITLE} Images")
  # Emgu.LiteRT.LM.Maui.CV/: ChatPage's camera and sound monitors and the exercise counter (kept out of Emgu.LiteRT.LM.Maui so
  # that package needs neither Emgu CV nor the detectors).
  SET(EMGU_LITERT_LM_MAUI_CV_NUGET_ID "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_ID}.CV")
  SET(EMGU_LITERT_LM_MAUI_CV_NUGET_TITLE "${EMGU_LITERT_LM_MAUI_CONTROL_NUGET_TITLE} CV")

  SET(EMGU_LITERT_UTIL_NUGET_ID "${EMGU_LITERT_NUGET_ID}.Util")
  SET(EMGU_LITERT_UTIL_NUGET_TITLE "${EMGU_LITERT_NUGET_TITLE} Util")

  # Emgu.TF.Lite (folder, csproj, AssemblyName, nuget PackageId and C# namespace all Emgu.TF.Lite
  # again) is the TensorFlow Lite Interpreter API wrapper; EMGU_TFLITE_NUGET_ID is its own
  # managed package id - a literal, not derived from EMGU_LITERT_NUGET_ID like its siblings, since
  # the package itself isn't named Emgu.LiteRT.* - distinct from EMGU_TFLITE_WINDOWS_NUGET_ID
  # below (the native tfliteextern.dll runtime package for Windows, also a literal Emgu.TF.Lite.*
  # id now rather than derived from EMGU_LITERT_NUGET_ID).
  SET(EMGU_TFLITE_NUGET_ID "Emgu.TF.Lite")
  SET(EMGU_TFLITE_NUGET_TITLE "Emgu TF Lite")

  # tfliteextern.a (TensorFlow Lite with it, statically) for Blazor WebAssembly apps, with a .targets file that links it into
  # the app, as Emgu CV's Emgu.CV.runtime.webassembly. Depends on the managed Emgu.TF.Lite.
  SET(EMGU_TFLITE_WEBASSEMBLY_NUGET_ID "${EMGU_TFLITE_NUGET_ID}.runtime.webassembly")
  SET(EMGU_TFLITE_WEBASSEMBLY_NUGET_TITLE "Native runtime (tfliteextern) of Emgu TF Lite for WebAssembly")

  # Emgu.TF.Lite.ImageIO/ -
  # NativeImageIO/JpegData, its own managed package - a literal package id, not derived from
  # EMGU_LITERT_NUGET_ID like its siblings, since the project itself isn't named Emgu.LiteRT.*.
  # Depends on Emgu.LiteRT.Util and Emgu.TF.Lite.
  SET(EMGU_TFLITE_IMAGEIO_NUGET_ID "${EMGU_TFLITE_NUGET_ID}.ImageIO")
  SET(EMGU_TFLITE_IMAGEIO_NUGET_TITLE "${EMGU_TFLITE_NUGET_TITLE} ImageIO")

  # Interpreter API (Emgu.TF.Lite), not LiteRT's own CompiledModel API.
  SET(EMGU_TFLITE_MODELS_NUGET_ID "${EMGU_TFLITE_NUGET_ID}.Models")
  SET(EMGU_TFLITE_MODELS_NUGET_TITLE "${EMGU_TFLITE_NUGET_TITLE} Models")
  # Emgu.LiteRT.Models/: the same models run with LiteRT's CompiledModel API (Emgu.LiteRT).
  SET(EMGU_LITERT_MODELS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.Models")
  SET(EMGU_LITERT_MODELS_NUGET_TITLE "${EMGU_LITERT_NUGET_TITLE} Models")
  # Emgu.LiteRT.Models.CV/: the detectors and image input that need Emgu CV (kept out of Emgu.LiteRT.Models so that package has no Emgu CV dependency).
  SET(EMGU_LITERT_MODELS_CV_NUGET_ID "${EMGU_LITERT_MODELS_NUGET_ID}.CV")
  SET(EMGU_LITERT_MODELS_CV_NUGET_TITLE "${EMGU_LITERT_MODELS_NUGET_TITLE} CV")
  # Emgu.LiteRT.Models.CV.Maui/: the live camera for those detectors in a MAUI app (Emgu CV's MAUI runtime).
  SET(EMGU_LITERT_MODELS_CV_MAUI_NUGET_ID "${EMGU_LITERT_MODELS_CV_NUGET_ID}.Maui")
  SET(EMGU_LITERT_MODELS_CV_MAUI_NUGET_TITLE "${EMGU_LITERT_MODELS_CV_NUGET_TITLE} MAUI")

  # Select the paired core before configuring dependent runtime package IDs.
  SET(EMGU_LITERT_WEBGPU_WINDOWS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.WebGPU.runtime.windows")
  SET(EMGU_WINDOWS_GPU_BUNDLE_DIR "${CMAKE_CURRENT_SOURCE_DIR}/.tmp/wgpu/artifacts" CACHE PATH "Source-built Windows WebGPU bundle")
  SET(HAVE_WINDOWS_LITERT_GPU OFF)
  IF(WIN32 AND EXISTS "${EMGU_WINDOWS_GPU_BUNDLE_DIR}/gpu-build.json")
    EXECUTE_PROCESS(COMMAND powershell -NoProfile -ExecutionPolicy Bypass -File
      "${CMAKE_CURRENT_SOURCE_DIR}/platforms/windows/validate_windows_gpu.ps1"
      -BundleDirectory "${EMGU_WINDOWS_GPU_BUNDLE_DIR}" RESULT_VARIABLE EMGU_GPU_VALIDATE_RESULT)
    IF(NOT EMGU_GPU_VALIDATE_RESULT EQUAL 0)
      MESSAGE(FATAL_ERROR "Windows GPU bundle validation failed; rebuild it with bazel_build_windows_gpu.ps1")
    ENDIF()
    SET(HAVE_WINDOWS_LITERT_GPU ON)
  ENDIF()
  # NVIDIA TensorRT-RTX (LiteRT-LM's "npu" backend on Windows, platforms/windows/README.windows-tensorrt.md):
  # Emgu.LiteRT.NVIDIA.runtime.windows, LiteRT's NVIDIA plugins (lib/runtimes/win-x64/nvidia, built by bazel_build_litert.ps1),
  # depends on Emgu.runtime.windows.tensorrt.rtx (NVIDIA's tensorrt_rtx_1_7.dll from the SDK in TENSORRT_RTX_ROOT, versioned as
  # TensorRT-RTX, as Emgu CV's Emgu.runtime.windows.cuda.* packages are versioned as CUDA) and on Emgu CV's published
  # Emgu.runtime.windows.cuda.rt for cudart64_12.dll (12.8.100 ran the plugins built with CUDA 12.9: the CUDA runtime is
  # compatible within a major version). Each is built only when its files are there.
  SET(EMGU_LITERT_NVIDIA_WINDOWS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.NVIDIA.runtime.windows")
  SET(EMGU_TENSORRT_RTX_NUGET_ID "Emgu.runtime.windows.tensorrt.rtx")
  SET(EMGU_CUDART_NUGET_ID "Emgu.runtime.windows.cuda.rt")
  SET(EMGU_CUDART_NUGET_VERSION_RANGE "[12.8.100,13.0)")
  # Emgu CV's CUDA runtime package for CUDA 12.9 (Emgu CV publishes 12.8.100, not 12.9), built from the CUDA 12.9 toolkit
  # when it is installed, versioned as the CUDA runtime library itself: version.json's cuda_cudart (12.9.79 in CUDA 12.9
  # Update 2, the toolkit's 12.9.2; cudart64_12.dll describes itself as "NVIDIA CUDA Runtime, Version 12.9.79"). Emgu CV
  # versions its builds with NPP's build number instead (its 13.2.44 and 13.5.93), which says nothing about the runtime.
  # The NVIDIA package then depends on it.
  SET(HAVE_WINDOWS_CUDART_12 OFF)
  SET(EMGU_CUDA_12_ROOT "$ENV{CUDA_PATH_V12_9}")
  IF(NOT EMGU_CUDA_12_ROOT)
    SET(EMGU_CUDA_12_ROOT "$ENV{ProgramW6432}/NVIDIA GPU Computing Toolkit/CUDA/v12.9")
  ENDIF()
  IF(WIN32 AND EXISTS "${EMGU_CUDA_12_ROOT}/bin/cudart64_12.dll" AND EXISTS "${EMGU_CUDA_12_ROOT}/bin/curand64_10.dll"
     AND EXISTS "${EMGU_CUDA_12_ROOT}/version.json" AND EXISTS "${EMGU_CUDA_12_ROOT}/LICENSE")
    FILE(READ "${EMGU_CUDA_12_ROOT}/version.json" EMGU_CUDA_12_VERSION_JSON)
    STRING(JSON EMGU_CUDART_LIBRARY_VERSION ERROR_VARIABLE EMGU_CUDART_JSON_ERROR GET "${EMGU_CUDA_12_VERSION_JSON}" cuda_cudart version)
    IF(NOT EMGU_CUDART_JSON_ERROR AND EMGU_CUDART_LIBRARY_VERSION MATCHES "^12\\.9\\.[0-9]+$")
      SET(EMGU_CUDA_12_VERSION "12.9")
      SET(EMGU_CUDART_VERSION "${EMGU_CUDART_LIBRARY_VERSION}")
      SET(EMGU_CUDART_NUGET_VERSION_RANGE "[${EMGU_CUDART_VERSION},13.0)")
      FILE(TO_CMAKE_PATH "${EMGU_CUDA_12_ROOT}" EMGU_CUDA_12_ROOT_NUSPEC)
      SET(HAVE_WINDOWS_CUDART_12 ON)
      MESSAGE(STATUS "CUDA ${EMGU_CUDA_12_VERSION} found in ${EMGU_CUDA_12_ROOT}: building ${EMGU_CUDART_NUGET_ID} ${EMGU_CUDART_VERSION}")
    ENDIF()
  ENDIF()
  SET(EMGU_TENSORRT_RTX_ROOT "$ENV{TENSORRT_RTX_ROOT}" CACHE PATH "NVIDIA TensorRT for RTX SDK (the folder with bin, include and lib), for Emgu.runtime.windows.tensorrt.rtx")
  SET(HAVE_WINDOWS_TENSORRT_RTX OFF)
  IF(EMGU_TENSORRT_RTX_ROOT AND EXISTS "${EMGU_TENSORRT_RTX_ROOT}/include/NvInferVersion.h")
    FILE(STRINGS "${EMGU_TENSORRT_RTX_ROOT}/include/NvInferVersion.h" EMGU_TRT_RTX_VERSION_LINES REGEX "^#define TRT_(MAJOR|MINOR|PATCH|BUILD)_RTX ")
    FOREACH(EMGU_TRT_PART MAJOR MINOR PATCH BUILD)
      STRING(REGEX MATCH "TRT_${EMGU_TRT_PART}_RTX ([0-9]+)" EMGU_TRT_MATCH "${EMGU_TRT_RTX_VERSION_LINES}")
      SET(EMGU_TRT_RTX_${EMGU_TRT_PART} "${CMAKE_MATCH_1}")
    ENDFOREACH()
    SET(EMGU_TENSORRT_RTX_VERSION "${EMGU_TRT_RTX_MAJOR}.${EMGU_TRT_RTX_MINOR}.${EMGU_TRT_RTX_PATCH}.${EMGU_TRT_RTX_BUILD}")
    SET(EMGU_TENSORRT_RTX_DLL_SUFFIX "${EMGU_TRT_RTX_MAJOR}_${EMGU_TRT_RTX_MINOR}")
    # The SDK this repository's plugins link: the build for CUDA 12 (cudart64_12.dll).
    SET(EMGU_TENSORRT_RTX_CUDA_VERSION "12")
    FILE(TO_CMAKE_PATH "${EMGU_TENSORRT_RTX_ROOT}" EMGU_TENSORRT_RTX_ROOT_NUSPEC)
    IF(WIN32 AND EXISTS "${EMGU_TENSORRT_RTX_ROOT}/bin/tensorrt_rtx_${EMGU_TENSORRT_RTX_DLL_SUFFIX}.dll")
      SET(HAVE_WINDOWS_TENSORRT_RTX ON)
      MESSAGE(STATUS "TensorRT for RTX ${EMGU_TENSORRT_RTX_VERSION} found in ${EMGU_TENSORRT_RTX_ROOT}: building ${EMGU_TENSORRT_RTX_NUGET_ID}")
    ENDIF()
  ENDIF()
  SET(HAVE_WINDOWS_LITERT_NVIDIA OFF)
  IF(HAVE_WINDOWS_TENSORRT_RTX AND EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/win-x64/nvidia/libLiteRtCompilerPlugin_Nvidia.so"
     AND EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/win-x64/nvidia/libLiteRtDispatch_Nvidia.so")
    SET(HAVE_WINDOWS_LITERT_NVIDIA ON)
  ENDIF()

  SET(EMGU_LITERT_WINDOWS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.runtime.windows")
  #IF ("${LICENSE_TYPE}" STREQUAL "Commercial")
  #  SET(EMGU_LITERT_WINDOWS_NUGET_ID "${EMGU_LITERT_WINDOWS_NUGET_ID}-CR")  
  #ENDIF()
  SET(EMGU_LITERT_WINDOWS_NUGET_TITLE "Native runtime of ${EMGU_LITERT_NUGET_TITLE} for Windows")

  # tfliteextern.dll (the TensorFlow Lite Interpreter C API wrapper Emgu.TF.Lite/Emgu.LiteRT.Util
  # P/Invoke) is packaged separately from libLiteRt.dll (${EMGU_LITERT_WINDOWS_NUGET_ID} above,
  # which Emgu.LiteRT's CompiledModel API P/Invokes directly), with a nuget dependency on it -
  # see EMGU_TFLITE_WINDOWS_NUGET_DEPENDENCY below.
  SET(EMGU_TFLITE_WINDOWS_NUGET_ID "Emgu.TF.Lite.runtime.windows")
  SET(EMGU_TFLITE_WINDOWS_NUGET_TITLE "Native runtime (tfliteextern) of Emgu TF Lite for Windows")

  # liblitert-lm.dll (LiteRT-LM's C API runtime, built by bazel_build_litert.ps1) is packaged
  # separately from libLiteRt.dll (${EMGU_LITERT_WINDOWS_NUGET_ID} above), with a nuget dependency
  # on it - see EMGU_LITERT_LM_WINDOWS_NUGET_DEPENDENCY below. Unlike EMGUTF_LITE_TFLITE_WINDOWS_
  # NUGET_ID, this one derives from EMGU_LITERT_LM_NUGET_ID normally: Emgu.LiteRT.LM already fits
  # the Emgu.LiteRT.* convention (it's the managed wrapper's own name), unlike Emgu.TF.Lite.
  SET(EMGU_LITERT_LM_WINDOWS_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.runtime.windows")
  SET(EMGU_LITERT_LM_WINDOWS_NUGET_TITLE "Native runtime (liblitert-lm) of ${EMGU_LITERT_LM_NUGET_TITLE} for Windows")

  SET(EMGU_LITERT_MACOS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.runtime.macos")
  SET(EMGU_LITERT_MACOS_NUGET_TITLE "Native runtime of ${EMGU_LITERT_NUGET_TITLE} for Mac OS console or asp.net application. (not for MAUI)")	
  # libtfliteextern.dylib (the TensorFlow Lite Interpreter C API wrapper Emgu.TF.Lite P/Invokes) is packaged
  # separately from libLiteRt.dylib (${EMGU_LITERT_MACOS_NUGET_ID} above), with a nuget dependency on it, as on
  # Windows and Ubuntu - see EMGU_TFLITE_MACOS_NUGET_DEPENDENCY below.
  SET(EMGU_TFLITE_MACOS_NUGET_ID "${EMGU_TFLITE_NUGET_ID}.runtime.macos")
  SET(EMGU_TFLITE_MACOS_NUGET_TITLE "Native runtime (tfliteextern) of Emgu TF Lite for Mac OS console or asp.net application. (not for MAUI)")
  # liblitert-lm.dylib (LiteRT-LM's C API, Apple Silicon only) and the libraries that go with it are packaged
  # separately from ${EMGU_LITERT_MACOS_NUGET_ID} above (libtfliteextern.dylib/libLiteRt.dylib), with a nuget
  # dependency on it, as on Windows and Linux - see EMGU_LITERT_LM_MACOS_NUGET_DEPENDENCY below. Only built when
  # lib/runtimes/osx/native/liblitert-lm.dylib exists (HAVE_MACOS_LITERT_LM, below).
  SET(EMGU_LITERT_LM_MACOS_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.runtime.macos")
  SET(EMGU_LITERT_LM_MACOS_NUGET_TITLE "Native runtime (liblitert-lm) of ${EMGU_LITERT_LM_NUGET_TITLE} for Mac OS console or asp.net application. (not for MAUI)")
  # Emgu.LiteRT.Metal.runtime.macos: LiteRT's GPU (Metal) accelerator for plain macOS apps, an optional add-on to
  # ${EMGU_LITERT_MACOS_NUGET_ID} (whose libLiteRt.dylib loads it) that nothing depends on. Only built when
  # lib/runtimes/osx/native/libLiteRtMetalAccelerator.dylib exists (HAVE_MACOS_LITERT_METAL, below).
  SET(EMGU_LITERT_METAL_MACOS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.Metal.runtime.macos")
  SET(EMGU_LITERT_METAL_MACOS_NUGET_TITLE "GPU (Metal) accelerator of ${EMGU_LITERT_NUGET_TITLE} for Mac OS console or asp.net application. (not for MAUI)")
  # Emgu.LiteRT.WebGPU.runtime.macos: LiteRT's GPU (WebGPU) accelerator and the Dawn it needs, an optional alternative to
  # the Metal one above (LiteRT tries WebGPU first when both are installed). Only built when
  # lib/runtimes/osx/native/libLiteRtWebGpuAccelerator.dylib and libwebgpu_dawn.dylib exist (HAVE_MACOS_LITERT_WEBGPU, below).
  SET(EMGU_LITERT_WEBGPU_MACOS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.WebGPU.runtime.macos")
  SET(EMGU_LITERT_WEBGPU_MACOS_NUGET_TITLE "GPU (WebGPU) accelerator of ${EMGU_LITERT_NUGET_TITLE} for Mac OS console or asp.net application. (not for MAUI)")
  
  SET(EMGU_LITERT_UBUNTU_NUGET_ID "${EMGU_LITERT_NUGET_ID}.runtime.${NUGET_NATIVE_PLATFORM_ID_UBUNTU}") 
  SET(EMGU_LITERT_UBUNTU_NUGET_TITLE "Native runtime of ${EMGU_LITERT_NUGET_TITLE} for Ubuntu")

  # libtfliteextern.so (the TensorFlow Lite Interpreter C API wrapper Emgu.TF.Lite P/Invokes) is packaged
  # separately from libLiteRt.so (${EMGU_LITERT_UBUNTU_NUGET_ID} above), with a nuget dependency on it, as on
  # Windows (${EMGU_TFLITE_WINDOWS_NUGET_ID}) - see EMGU_TFLITE_UBUNTU_NUGET_DEPENDENCY below. Its id keeps the dot
  # of the existing nuget.org packages (Emgu.TF.Lite.runtime.ubuntu.24.04-x64), see NUGET_NATIVE_PLATFORM_ID_UBUNTU_TFLITE.
  SET(EMGU_TFLITE_UBUNTU_NUGET_ID "${EMGU_TFLITE_NUGET_ID}.runtime.${NUGET_NATIVE_PLATFORM_ID_UBUNTU_TFLITE}")
  SET(EMGU_TFLITE_UBUNTU_NUGET_TITLE "Native runtime (tfliteextern) of Emgu TF Lite for Ubuntu")

  # liblitert-lm.so (LiteRT-LM's own C API, P/Invoked directly by Emgu.LiteRT.LM) and the prebuilt
  # libGemmaModelConstraintProvider.so it depends on are packaged separately from
  # ${EMGU_LITERT_UBUNTU_NUGET_ID} above (libLiteRt.so), with a nuget dependency on
  # it - see EMGU_LITERT_LM_UBUNTU_NUGET_DEPENDENCY below.
  SET(EMGU_LITERT_LM_UBUNTU_NUGET_ID "${EMGU_LITERT_NUGET_ID}.LM.runtime.${NUGET_NATIVE_PLATFORM_ID_UBUNTU}")
  SET(EMGU_LITERT_LM_UBUNTU_NUGET_TITLE "Native runtime (liblitert-lm) of ${EMGU_LITERT_NUGET_TITLE} for Ubuntu")

  # NVIDIA TensorRT-RTX on Ubuntu x64 (platforms/ubuntu/README.ubuntu-tensorrt.md), as on Windows above:
  # Emgu.LiteRT.NVIDIA.runtime.ubuntu-<version>-x64, LiteRT's NVIDIA plugins (lib/runtimes/ubuntu-x64/nvidia, built by
  # platforms/ubuntu/<version>/bazel_build_litert), named and versioned as the LiteRT-LM package whose patched
  # liblitert-lm.so it needs. It depends on NVIDIA's runtimes, which aren't tied to a distro: Emgu.runtime.linux.tensorrt.rtx
  # (libtensorrt_rtx.so.1 from the SDK's lib folder, TENSORRT_RTX_ROOT) and Emgu.runtime.linux.cuda.rt (libcudart.so.12 from
  # CUDA 12.9, CUDA_HOME or /usr/local/cuda-12.9), both under runtimes/linux-x64/native. Each is built only when its files are there.
  SET(EMGU_LITERT_NVIDIA_UBUNTU_NUGET_ID "${EMGU_LITERT_NUGET_ID}.NVIDIA.runtime.${NUGET_NATIVE_PLATFORM_ID_UBUNTU}")
  SET(EMGU_TENSORRT_RTX_LINUX_NUGET_ID "Emgu.runtime.linux.tensorrt.rtx")
  SET(EMGU_CUDART_LINUX_NUGET_ID "Emgu.runtime.linux.cuda.rt")
  SET(HAVE_LINUX_CUDART_12 OFF)
  SET(EMGU_CUDA_12_LINUX_ROOT "$ENV{CUDA_HOME}")
  IF(NOT EMGU_CUDA_12_LINUX_ROOT)
    SET(EMGU_CUDA_12_LINUX_ROOT "/usr/local/cuda-12.9")
  ENDIF()
  IF(NOT WIN32 AND EXISTS "${EMGU_CUDA_12_LINUX_ROOT}/lib64/libcudart.so.12" AND EXISTS "${EMGU_CUDA_12_LINUX_ROOT}/version.json"
     AND EXISTS "${EMGU_CUDA_12_LINUX_ROOT}/EULA.txt")
    FILE(READ "${EMGU_CUDA_12_LINUX_ROOT}/version.json" EMGU_CUDA_12_LINUX_VERSION_JSON)
    STRING(JSON EMGU_CUDART_LINUX_VERSION ERROR_VARIABLE EMGU_CUDART_LINUX_JSON_ERROR GET "${EMGU_CUDA_12_LINUX_VERSION_JSON}" cuda_cudart version)
    IF(NOT EMGU_CUDART_LINUX_JSON_ERROR AND EMGU_CUDART_LINUX_VERSION MATCHES "^12\\.[0-9]+\\.[0-9]+$")
      SET(EMGU_CUDART_LINUX_NUGET_VERSION_RANGE "[${EMGU_CUDART_LINUX_VERSION},13.0)")
      SET(HAVE_LINUX_CUDART_12 ON)
      MESSAGE(STATUS "CUDA runtime ${EMGU_CUDART_LINUX_VERSION} found in ${EMGU_CUDA_12_LINUX_ROOT}: building ${EMGU_CUDART_LINUX_NUGET_ID}")
    ENDIF()
  ENDIF()
  SET(HAVE_LINUX_TENSORRT_RTX OFF)
  IF(NOT WIN32 AND EMGU_TENSORRT_RTX_VERSION AND EXISTS "${EMGU_TENSORRT_RTX_ROOT}/lib/libtensorrt_rtx.so.${EMGU_TRT_RTX_MAJOR}")
    SET(HAVE_LINUX_TENSORRT_RTX ON)
    MESSAGE(STATUS "TensorRT for RTX ${EMGU_TENSORRT_RTX_VERSION} found in ${EMGU_TENSORRT_RTX_ROOT}: building ${EMGU_TENSORRT_RTX_LINUX_NUGET_ID}")
  ENDIF()
  # The plugins need both runtimes: built only with them (the plugin package depends on their exact versions).
  SET(HAVE_UBUNTU_LITERT_NVIDIA OFF)
  IF(HAVE_LINUX_TENSORRT_RTX AND HAVE_LINUX_CUDART_12
     AND EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/ubuntu-x64/nvidia/libLiteRtCompilerPlugin_Nvidia.so"
     AND EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/ubuntu-x64/nvidia/libLiteRtDispatch_Nvidia.so"
     AND EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/ubuntu-x64/native/liblitert-lm.so")
    SET(HAVE_UBUNTU_LITERT_NVIDIA ON)
    MESSAGE(STATUS "LiteRT's NVIDIA plugins found in lib/runtimes/ubuntu-x64/nvidia: building ${EMGU_LITERT_NVIDIA_UBUNTU_NUGET_ID}")
  ENDIF()

  SET(EMGU_LITERT_MAUI_ANDROID_NUGET_ID "${EMGU_LITERT_NUGET_ID}.runtime.maui.android")
  SET(EMGU_LITERT_MAUI_ANDROID_NUGET_TITLE "Native runtime of ${EMGU_LITERT_NUGET_TITLE} for Maui Android")
  # Emgu.LiteRT.OpenCL.runtime.maui.android: LiteRT's GPU (OpenCL) accelerator plugin for Android, an optional
  # add-on to ${EMGU_LITERT_MAUI_ANDROID_NUGET_ID} (whose libLiteRt.so loads it) that nothing depends on - see
  # Emgu.LiteRT.Runtime/Maui/OpenCL/Android/.
  SET(EMGU_LITERT_OPENCL_MAUI_ANDROID_NUGET_ID "${EMGU_LITERT_NUGET_ID}.OpenCL.runtime.maui.android")
  SET(EMGU_LITERT_OPENCL_MAUI_ANDROID_NUGET_TITLE "GPU (OpenCL) accelerator of ${EMGU_LITERT_NUGET_TITLE} for Maui Android")

  # Emgu.LiteRT.LM.runtime.maui/.runtime.maui.android: the LiteRT-LM add-on counterparts of
  # Emgu.LiteRT.runtime.maui/.runtime.maui.android, kept as separate packages rather than folded
  # into the base ones - same split as Emgu.LiteRT.LM.runtime.windows/.runtime.ubuntu.* vs their
  # base siblings. See EMGU_LITERT_LM_MAUI_NUGET_DEPENDENCY below and
  # Emgu.LiteRT.Runtime/Maui/LM/.
  SET(EMGU_LITERT_LM_MAUI_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.runtime.maui")
  SET(EMGU_LITERT_LM_MAUI_NUGET_TITLE "${EMGU_LITERT_LM_NUGET_TITLE} for MAUI Native Runtime")
  SET(EMGU_LITERT_LM_MAUI_ANDROID_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.runtime.maui.android")
  SET(EMGU_LITERT_LM_MAUI_ANDROID_NUGET_TITLE "${EMGU_LITERT_LM_NUGET_TITLE} for MAUI Android")
  SET(EMGU_LITERT_LM_MAUI_IOS_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.runtime.maui.ios")
  SET(EMGU_LITERT_LM_MAUI_IOS_NUGET_TITLE "${EMGU_LITERT_LM_NUGET_TITLE} for MAUI iOS")
  SET(EMGU_LITERT_LM_MAUI_MACOS_NUGET_ID "${EMGU_LITERT_LM_NUGET_ID}.runtime.maui.macos")
  SET(EMGU_LITERT_LM_MAUI_MACOS_NUGET_TITLE "${EMGU_LITERT_LM_NUGET_TITLE} for MAUI Mac Catalyst")
  # Emgu.LiteRT.Metal.runtime.maui.macos: LiteRT's GPU (Metal) accelerator plugin for Mac Catalyst, an optional add-on
  # to ${EMGU_LITERT_LM_MAUI_MACOS_NUGET_ID} (whose libLiteRt.dylib loads it) that nothing depends on - see
  # Emgu.LiteRT.Runtime/Maui/Metal/Mac/.
  SET(EMGU_LITERT_METAL_MAUI_MACOS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.Metal.runtime.maui.macos")
  SET(EMGU_LITERT_METAL_MAUI_MACOS_NUGET_TITLE "GPU (Metal) accelerator of ${EMGU_LITERT_NUGET_TITLE} for Maui Mac Catalyst")
  # Emgu.LiteRT.WebGPU.runtime.maui.macos: the WebGPU accelerator and Dawn for Mac Catalyst - see
  # Emgu.LiteRT.Runtime/Maui/WebGPU/Mac/.
  SET(EMGU_LITERT_WEBGPU_MAUI_MACOS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.WebGPU.runtime.maui.macos")
  SET(EMGU_LITERT_WEBGPU_MAUI_MACOS_NUGET_TITLE "GPU (WebGPU) accelerator of ${EMGU_LITERT_NUGET_TITLE} for Maui Mac Catalyst")
  # Emgu.LiteRT.Metal.runtime.maui.ios: LiteRT's GPU (Metal) accelerator framework for iOS, an optional add-on to
  # ${EMGU_LITERT_MAUI_IOS_NUGET_ID} (whose LiteRt.framework loads it) that nothing depends on - see
  # Emgu.LiteRT.Runtime/Maui/Metal/iOS/.
  SET(EMGU_LITERT_METAL_MAUI_IOS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.Metal.runtime.maui.ios")
  SET(EMGU_LITERT_METAL_MAUI_IOS_NUGET_TITLE "GPU (Metal) accelerator of ${EMGU_LITERT_NUGET_TITLE} for Maui iOS")

  SET(EMGU_LITERT_MAUI_IOS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.runtime.maui.ios")
  SET(EMGU_LITERT_MAUI_IOS_NUGET_TITLE "Native runtime of ${EMGU_LITERT_NUGET_TITLE} for Maui iOS")	
  
  SET(EMGU_LITERT_MAUI_MACOS_NUGET_ID "${EMGU_LITERT_NUGET_ID}.runtime.maui.macos")  
  SET(EMGU_LITERT_MAUI_MACOS_NUGET_TITLE "Native runtime of ${EMGU_LITERT_NUGET_TITLE} for Maui MacOS")	
  
  
  # Set before the first SignBinary.Targets below (the MAUI runtime projects): it used to be set
  # further down, so their SignBinary.Targets came out empty and they were never signed.
  #Sign Binary
  SET(EMGU_LITERT_POST_PROCESS_BINARY "")
  IF(EMGU_SIGN_FOUND AND WIN32)
    file(TO_NATIVE_PATH ${EMGU_SIGN_EXECUTABLE} EMGU_SIGN_EXECUTABLE_NATIVE_PATH)
    file(TO_NATIVE_PATH ${SIGNTOOL_EXECUTABLE} SIGNTOOL_EXECUTABLE_NATIVE_PATH)
    # Every signed project's signing step funnels through this one wrapper, which
    # takes a session-wide named Mutex before calling EmguSign.bat - see
    # cmake/scripts/sign-with-lock.ps1 for why a CMake/MSBuild-level fix (serializing
    # one project's own TargetFrameworks, or one top-level build invocation) isn't
    # enough: unrelated top-level builds can still race here too.
    #
    # It signs the intermediate assembly in obj right after CoreCompile, and only when
    # CoreCompile wrote a new one (Inputs/Outputs against a stamp touched after signing).
    # It used to sign the copy in bin after PostBuildEvent, which runs on every build:
    # the obj copy stayed unsigned, so each later visit of the project (the ~35 dotnet
    # builds each walk the shared references again) copied the unsigned obj DLL over the
    # signed one (a different size) and signed it again - 410 signings of 111 assemblies,
    # Emgu.LiteRT.Util 23 times (2026-12-16). Now the signed obj DLL is what is copied to
    # bin, so the two match and nothing is copied or signed again until a recompile.
    file(TO_NATIVE_PATH "${CMAKE_CURRENT_SOURCE_DIR}/cmake/scripts/sign-with-lock.ps1" EMGU_SIGN_LOCK_SCRIPT_NATIVE_PATH)
	  SET(EMGU_LITERT_POST_PROCESS_BINARY "${EMGU_LITERT_POST_PROCESS_BINARY}
	<Target Name=\"PostProcessBinary\" AfterTargets=\"CoreCompile\" BeforeTargets=\"CopyFilesToOutputDirectory\" Inputs=\"@(IntermediateAssembly)\" Outputs=\"$(ProjectDir)$(IntermediateOutputPath)$(AssemblyName).authenticode.stamp\" Condition=\"Exists('${EMGU_SIGN_EXECUTABLE_NATIVE_PATH}')\">
    <Message Text=\"Signing @(IntermediateAssembly->'%(FullPath)')\" Importance=\"high\" />
	<MakeDir Directories=\"$(ProjectDir)$(IntermediateOutputPath)signed\"/>
    <Exec Command='powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"${EMGU_SIGN_LOCK_SCRIPT_NATIVE_PATH}\" -SignExecutable \"${EMGU_SIGN_EXECUTABLE_NATIVE_PATH}\" -InputFile \"%(IntermediateAssembly.FullPath)\" -OutputDir \"$(ProjectDir)$(IntermediateOutputPath)signed\" -SignToolExecutable \"${SIGNTOOL_EXECUTABLE_NATIVE_PATH}\"' />
	<Touch Files=\"$(ProjectDir)$(IntermediateOutputPath)$(AssemblyName).authenticode.stamp\" AlwaysCreate=\"true\" />
	<ItemGroup>
	  <FileWrites Include=\"$(ProjectDir)$(IntermediateOutputPath)$(AssemblyName).authenticode.stamp\" />
	</ItemGroup>
	</Target>")
  ENDIF()

  #IF (HAVE_ANDROID_LITE)
	CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.maui.android.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Android/Directory.Build.props)
	IF(EMGU_SIGN_FOUND AND WIN32)
      CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Android/SignBinary.Targets)
    ENDIF()
    IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
      CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Android/SignPkg.Targets)
    ENDIF()
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.maui.android.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Android/docs/README.md)
  #ENDIF()

  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.runtime.webassembly.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/WebAssembly/Directory.Build.props)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.runtime.webassembly.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/WebAssembly/docs/README.md)
  IF(EMGU_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/WebAssembly/SignBinary.Targets)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/WebAssembly/SignPkg.Targets)
  ENDIF()

  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.OpenCL.runtime.maui.android.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/OpenCL/Android/Directory.Build.props)
  IF(EMGU_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/OpenCL/Android/SignBinary.Targets)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/OpenCL/Android/SignPkg.Targets)
  ENDIF()
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.OpenCL.runtime.maui.android.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/OpenCL/Android/docs/README.md)

  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.maui.android.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/Android/Directory.Build.props)
  IF(EMGU_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/Android/SignBinary.Targets)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/Android/SignPkg.Targets)
  ENDIF()
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.maui.android.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/Android/docs/README.md)

  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.maui.ios.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/iOS/Directory.Build.props)
  IF(EMGU_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/iOS/SignBinary.Targets)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/iOS/SignPkg.Targets)
  ENDIF()
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.maui.ios.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/iOS/docs/README.md)

  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Metal.runtime.maui.macos.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Metal/Mac/Directory.Build.props)
  IF(EMGU_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Metal/Mac/SignBinary.Targets)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Metal/Mac/SignPkg.Targets)
  ENDIF()
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Metal.runtime.maui.macos.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Metal/Mac/docs/README.md)

  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.WebGPU.runtime.maui.macos.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/WebGPU/Mac/Directory.Build.props)
  IF(EMGU_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/WebGPU/Mac/SignBinary.Targets)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/WebGPU/Mac/SignPkg.Targets)
  ENDIF()
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.WebGPU.runtime.maui.macos.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/WebGPU/Mac/docs/README.md)

  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Metal.runtime.maui.ios.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Metal/iOS/Directory.Build.props)
  IF(EMGU_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Metal/iOS/SignBinary.Targets)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Metal/iOS/SignPkg.Targets)
  ENDIF()
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Metal.runtime.maui.ios.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Metal/iOS/docs/README.md)

  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.maui.macos.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/Mac/Directory.Build.props)
  IF(EMGU_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/Mac/SignBinary.Targets)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/Mac/SignPkg.Targets)
  ENDIF()
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.maui.macos.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/Mac/docs/README.md)

  #IF (HAVE_IOS_LITE)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.maui.ios.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/iOS/Directory.Build.props)
  IF(EMGU_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/iOS/SignBinary.Targets)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/iOS/SignPkg.Targets)
  ENDIF()
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.maui.ios.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/iOS/docs/README.md)
  #ENDIF()

  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.maui.macos.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Mac/Directory.Build.props)
  IF(EMGU_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Mac/SignBinary.Targets)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Mac/SignPkg.Targets)
  ENDIF()
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.maui.macos.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/Mac/docs/README.md)
  
  SET(HAVE_MAUI_LITE OFF)
  IF(HAVE_IOS_LITE AND HAVE_ANDROID_LITE AND HAVE_WINDESKTOP_LITE)
    SET (HAVE_MAUI_LITE ON)
  ENDIF()
  MESSAGE(STATUS "HAVE_MAUI_LITE: ${HAVE_MAUI_LITE}")

  SET(EMGU_LITERT_MAUI_NUGET_ID "${EMGU_LITERT_NUGET_ID}.runtime.maui${EMGUTF_LITE_RUNTIME_EXTRA_TAG}")
  SET(EMGU_LITERT_MAUI_NUGET_TITLE "${EMGU_LITERT_NUGET_TITLE} for MAUI Native Runtime")
  
  # Depends on the Tflite package (tfliteextern.dll), not ${EMGU_LITERT_WINDOWS_NUGET_ID} directly
  # (libLiteRt.dll only) - MAUI Windows needs both, and the Tflite package already depends on
  # ${EMGU_LITERT_WINDOWS_NUGET_ID}, so this pulls in both transitively.
  SET(EMGU_LITERT_MAUI_NUGET_DEPENDENCY "
  	<ItemGroup>
      <PackageReference Condition=\"$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'windows'\" Include=\"${EMGU_TFLITE_WINDOWS_NUGET_ID}\" Version=\"${EMGU_TFLITE_PACKAGE_VERSION}\">
	  </PackageReference>
    </ItemGroup>")
  # Emgu.LiteRT.LM.runtime.windows (liblitert-lm.dll) is NOT pulled in here - it's a separate,
  # optional add-on package (Emgu.LiteRT.LM.runtime.maui, see EMGU_LITERT_LM_MAUI_NUGET_DEPENDENCY
  # and Emgu.LiteRT.Runtime/Maui/LM/), same base/LM split used everywhere else in the repo
  # (Emgu.LiteRT vs Emgu.LiteRT.LM, Emgu.LiteRT.runtime.windows vs Emgu.LiteRT.LM.runtime.windows).
  # Only built when lib/runtimes/win-x64/native/liblitert-lm.dll exists (see HAVE_WINDOWS_LITERT_LM
  # further below, computed after this point in the file - re-checked here with the same EXISTS
  # test rather than reordering that block).
  # Android's Emgu.LiteRT.LM.runtime.maui.android is referenced unconditionally (a PackageReference,
  # not a ProjectReference - NuGet's cross-targeting restore evaluates every TargetFrameworks entry
  # of this multi-TFM project together and errors if a ProjectReference to an android-only project
  # can't be resolved for this project's other TFMs; PackageReference has no such problem). Gated on
  # HAVE_ANDROID_LITE the same way the base Emgu.LiteRT.runtime.maui's own android ProjectReference
  # is, not on whether liblitert-lm.so actually exists - same as that base reference, this one is
  # unconditional at the CMake-string level and relies on the android-TFM MSBuild Condition plus the
  # referenced package's own (possibly-empty, same as the base android package when no native binary
  # was built) content.
  SET(EMGU_LITERT_LM_MAUI_NUGET_DEPENDENCY "
	<ItemGroup>
    <PackageReference Condition=\"$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'android'\" Include=\"${EMGU_LITERT_LM_MAUI_ANDROID_NUGET_ID}\" Version=\"${EMGU_LITERT_LM_PACKAGE_VERSION}\">
	  </PackageReference>
  </ItemGroup>")
  # Emgu.LiteRT.LM.runtime.windows (liblitert-lm.dll) is optional - only built when
  # lib/runtimes/win-x64/native/liblitert-lm.dll exists (see HAVE_WINDOWS_LITERT_LM further below,
  # computed after this point in the file - re-checked here with the same EXISTS test rather than
  # reordering that block).
  # Emgu.LiteRT.LM.runtime.maui.ios (LiteRtLm.xcframework, built on macOS by
  # platforms/ios/bazel_build_xcframework) is likewise only added - together with the ios
  # TargetFramework it needs - when that framework exists, so hosts without it (e.g. Windows) don't
  # try to restore an iOS add-on package that was never built.
  SET(EMGU_LITERT_LM_MAUI_IOS_TFM "")
  IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/ios/LiteRtLm.xcframework")
    SET(EMGU_LITERT_LM_MAUI_IOS_TFM ";net${DOTNET_VERSION_MAJOR}.0-ios${IOS_TFM_VERSION}")
    SET(EMGU_LITERT_LM_MAUI_NUGET_DEPENDENCY "${EMGU_LITERT_LM_MAUI_NUGET_DEPENDENCY}
  	<ItemGroup>
      <PackageReference Condition=\"$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'ios'\" Include=\"${EMGU_LITERT_LM_MAUI_IOS_NUGET_ID}\" Version=\"${EMGU_LITERT_LM_PACKAGE_VERSION}\">
	  </PackageReference>
    </ItemGroup>")
  ENDIF()
  # Emgu.LiteRT.LM.runtime.maui.macos (Mac Catalyst, which loads the macOS liblitert-lm.dylib built by
  # platforms/macos/bazel_build_macos darwin_arm64) the same way, with the maccatalyst TargetFramework.
  SET(EMGU_LITERT_LM_MAUI_MACCATALYST_TFM "")
  IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/osx/native/liblitert-lm.dylib")
    SET(EMGU_LITERT_LM_MAUI_MACCATALYST_TFM ";net${DOTNET_VERSION_MAJOR}.0-maccatalyst${IOS_TFM_VERSION}")
    SET(EMGU_LITERT_LM_MAUI_NUGET_DEPENDENCY "${EMGU_LITERT_LM_MAUI_NUGET_DEPENDENCY}
  	<ItemGroup>
      <PackageReference Condition=\"$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'maccatalyst'\" Include=\"${EMGU_LITERT_LM_MAUI_MACOS_NUGET_ID}\" Version=\"${EMGU_LITERT_LM_PACKAGE_VERSION}\">
	  </PackageReference>
    </ItemGroup>")
  ENDIF()
  IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/win-x64/native/liblitert-lm.dll")
    SET(EMGU_LITERT_LM_MAUI_NUGET_DEPENDENCY "${EMGU_LITERT_LM_MAUI_NUGET_DEPENDENCY}
  	<ItemGroup>
      <PackageReference Condition=\"$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'windows'\" Include=\"${EMGU_LITERT_LM_WINDOWS_NUGET_ID}\" Version=\"${EMGU_LITERT_LM_PACKAGE_VERSION}\">
	  </PackageReference>
    </ItemGroup>")
  ENDIF()

  IF(EMGU_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/UI/SignBinary.Targets)
  ENDIF()
  IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/UI/SignPkg.Targets)
  ENDIF()


CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.maui.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/UI/docs/README.md)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.maui.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/UI/Directory.Build.props)

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.maui.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/docs/README.md)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.maui.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Runtime/Maui/LM/SignPkg.Targets)
ENDIF()

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.Maui.Demo.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Example/Maui/Directory.Build.props)
# The minimal chat sample (Emgu.LiteRT.Example/MauiChat): one page with Emgu.LiteRT.LM.Maui's ChatView.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.MauiChat.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Example/MauiChat/Directory.Build.props)
IF (HAVE_WINDESKTOP_LITE)
    IF (HAVE_WINDESKTOP_X64_LITE)
      SET(EMGU_WINDOWS_MSVCRT_X64_NUGET_TITLE "MSVC x64 runtime for windows")
	  SET(EMGU_WINDOWS_MSVCRT_X64_NUGET_FILE_LIST "${EMGU_WINDOWS_MSVCRT_X64_NUGET_FILE_LIST} 
	<file src=\"..\\..\\..\\lib\\runtimes\\win-x64\\native\\concrt*.dll\" target=\"runtimes\\win-x64\\native\" /> 
	<file src=\"..\\..\\..\\lib\\runtimes\\win-x64\\native\\msvcp*.dll\" target=\"runtimes\\win-x64\\native\" /> 
	<file src=\"..\\..\\..\\lib\\runtimes\\win-x64\\native\\vcruntime*.dll\" target=\"runtimes\\win-x64\\native\" />     
	<file src=\"..\\..\\..\\lib\\runtimes\\win-x64\\native\\vccorlib*.dll\" target=\"runtimes\\win-x64\\native\" />     
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
    <file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />")
    ENDIF()
	IF (HAVE_WINDESKTOP_X86_LITE)
      SET(EMGU_WINDOWS_MSVCRT_X86_NUGET_TITLE "MSVC x86 runtime for windows")
	  SET(EMGU_WINDOWS_MSVCRT_X86_NUGET_FILE_LIST "${EMGU_WINDOWS_MSVCRT_X86_NUGET_FILE_LIST} 
	<file src=\"..\\..\\..\\lib\\runtimes\\win-x86\\native\\concrt*.dll\" target=\"runtimes\\win-x86\\native\" /> 
	<file src=\"..\\..\\..\\lib\\runtimes\\win-x86\\native\\msvcp*.dll\" target=\"runtimes\\win-x86\\native\" /> 
	<file src=\"..\\..\\..\\lib\\runtimes\\win-x86\\native\\vcruntime*.dll\" target=\"runtimes\\win-x86\\native\" />     
	<file src=\"..\\..\\..\\lib\\runtimes\\win-x86\\native\\vccorlib*.dll\" target=\"runtimes\\win-x86\\native\" />     
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
    <file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />")
    ENDIF()
	IF(MSVC)
      SET(EMGU_WINDOWS_MSVCRT_VERSION ${CMAKE_CXX_COMPILER_VERSION})
	  string(REPLACE "." ";" EMGU_WINDOWS_MSVCRT_VERSION_LIST ${EMGU_WINDOWS_MSVCRT_VERSION})
	  list(GET EMGU_WINDOWS_MSVCRT_VERSION_LIST 0 EMGU_WINDOWS_MSVCRT_VERSION_MAJOR)
	  list(GET EMGU_WINDOWS_MSVCRT_VERSION_LIST 1 EMGU_WINDOWS_MSVCRT_VERSION_MINOR)
	  list(GET EMGU_WINDOWS_MSVCRT_VERSION_LIST 2 EMGU_WINDOWS_MSVCRT_VERSION_PATCH)
	  list(GET EMGU_WINDOWS_MSVCRT_VERSION_LIST 3 EMGU_WINDOWS_MSVCRT_VERSION_BUILD)
	  MESSAGE(STATUS "MSVCRT VERSION: ${EMGU_WINDOWS_MSVCRT_VERSION_MAJOR}.${EMGU_WINDOWS_MSVCRT_VERSION_MINOR}.${EMGU_WINDOWS_MSVCRT_VERSION_PATCH}.${EMGU_WINDOWS_MSVCRT_VERSION_BUILD}")
      SET(EMGU_WINDOWS_MSVCRT_NUGET_VERSION ${EMGU_WINDOWS_MSVCRT_VERSION})
	  IF ("${EMGU_WINDOWS_MSVCRT_VERSION_BUILD}" STREQUAL "0")
	    SET(EMGU_WINDOWS_MSVCRT_NUGET_VERSION "${EMGU_WINDOWS_MSVCRT_VERSION_MAJOR}.${EMGU_WINDOWS_MSVCRT_VERSION_MINOR}.${EMGU_WINDOWS_MSVCRT_VERSION_PATCH}")
	  ENDIF()
	  MESSAGE(STATUS "MSVCRT NUGET VERSION: ${EMGU_WINDOWS_MSVCRT_NUGET_VERSION}")
	  IF (HAVE_WINDESKTOP_X86_LITE)
	    SET(EMGU_LITERT_WINDOWS_NUGET_DEPENDENCY "${EMGU_LITERT_WINDOWS_NUGET_DEPENDENCY}
	  <dependency id=\"${EMGU_WINDOWS_MSVCRT_X86_NUGET_ID}\" version=\"${EMGU_WINDOWS_MSVCRT_VERSION}\" />
	  ")
	  ENDIF()
	  IF (HAVE_WINDESKTOP_X64_LITE)
	    SET(EMGU_LITERT_WINDOWS_NUGET_DEPENDENCY "${EMGU_LITERT_WINDOWS_NUGET_DEPENDENCY}
	  <dependency id=\"${EMGU_WINDOWS_MSVCRT_X64_NUGET_ID}\" version=\"${EMGU_WINDOWS_MSVCRT_VERSION}\" />
	  ")
	  ENDIF()
    ENDIF()

  # ${EMGU_LITERT_WINDOWS_NUGET_ID} contains only libLiteRt.dll (LiteRT's own runtime, which
  # Emgu.LiteRT's CompiledModel API P/Invokes directly). tfliteextern.dll (the TensorFlow Lite
  # Interpreter C API wrapper) is packaged separately, as ${EMGU_TFLITE_WINDOWS_NUGET_ID}
  # below, depending on this package rather than bundling both DLLs together.
  IF( HAVE_WINDESKTOP_X64_LITE )
  # libLiteRt.dll only comes from the Bazel build path (bazel_build_litert.ps1); the CMake path
  # (cmake_build_litert.ps1) only ever produces tfliteextern.dll. Guard on EXISTS, the same way
  # the macOS packaging below treats libLiteRt.dylib as optional, so a CMake-only build doesn't
  # fail to pack ${EMGU_LITERT_WINDOWS_NUGET_ID} over a file that was never built.
  SET(EMGU_WINDOWS_LITERT_CORE_FILE "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/win-x64/native/libLiteRt.dll")
  IF(HAVE_WINDOWS_LITERT_GPU)
    SET(EMGU_WINDOWS_LITERT_CORE_FILE "${EMGU_WINDOWS_GPU_BUNDLE_DIR}/libLiteRt.dll")
  ENDIF()
  IF(EXISTS "${EMGU_WINDOWS_LITERT_CORE_FILE}")
  SET(EMGU_LITERT_WINDOWS_NUGET_FILE_LIST "${EMGU_LITERT_WINDOWS_NUGET_FILE_LIST}
    <file src=\"${EMGU_WINDOWS_LITERT_CORE_FILE}\" target=\"runtimes\\win-x64\\native\" />
	")
  ENDIF()
  SET(EMGU_TFLITE_WINDOWS_NUGET_FILE_LIST "${EMGU_TFLITE_WINDOWS_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\win-x64\\native\\tfliteextern.dll\" target=\"runtimes\\win-x64\\native\" />
	")
  # liblitert-lm.dll (bazel_build_litert.ps1) is x64-only and not built with -TfliteexternOnly (since
  # LiteRT-LM v0.21.0 there is no prebuilt libGemmaModelConstraintProvider.dll to ship with it) - guard
  # the whole Emgu.LiteRT.LM.runtime.windows package (not just its file list, unlike libLiteRt.dll
  # above) on EXISTS, since unlike tfliteextern/libLiteRt this package has nothing to ship at all
  # when it's missing.
  SET(HAVE_WINDOWS_LITERT_LM OFF)
  IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/win-x64/native/liblitert-lm.dll")
    SET(HAVE_WINDOWS_LITERT_LM ON)
    SET(EMGU_LITERT_LM_WINDOWS_NUGET_FILE_LIST "${EMGU_LITERT_LM_WINDOWS_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\win-x64\\native\\liblitert-lm.dll\" target=\"runtimes\\win-x64\\native\" />
	")
    # Not webgpu_dawn.dll (Google's prebuilt Dawn, 13 MB): since LiteRT-LM v0.19.0 liblitert-lm.dll delay-loads it,
    # for its WebGPU sampler only, so it loads and runs on the CPU without it. It ships in the optional
    # Emgu.LiteRT.WebGPU.runtime.windows package (the Windows GPU bundle) instead.
  ENDIF()
  IF(HAVE_WINDOWS_LITERT_LM AND EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/win-x64/native/libomniextern.dll")
    SET(EMGU_LITERT_LM_WINDOWS_NUGET_FILE_LIST "${EMGU_LITERT_LM_WINDOWS_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\win-x64\\native\\libomniextern.dll\" target=\"runtimes\\win-x64\\native\" />
	")
  ENDIF()
  ENDIF()
  IF( HAVE_WINDESKTOP_X86_LITE )
  IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/win-x86/native/libLiteRt.dll")
  SET(EMGU_LITERT_WINDOWS_NUGET_FILE_LIST "${EMGU_LITERT_WINDOWS_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\win-x86\\native\\libLiteRt.dll\" target=\"runtimes\\win-x86\\native\" />
	")
  ENDIF()
  SET(EMGU_TFLITE_WINDOWS_NUGET_FILE_LIST "${EMGU_TFLITE_WINDOWS_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\win-x86\\native\\tfliteextern.dll\" target=\"runtimes\\win-x86\\native\" />
	")
  ENDIF()
  SET(EMGU_LITERT_WINDOWS_NUGET_FILE_LIST "${EMGU_LITERT_WINDOWS_NUGET_FILE_LIST}
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"README.md\" target=\"docs\\\" />")
  IF(HAVE_WINDOWS_LITERT_GPU)
    SET(EMGU_LITERT_WINDOWS_NUGET_FILE_LIST "${EMGU_LITERT_WINDOWS_NUGET_FILE_LIST}
    <file src=\"Emgu.LiteRT.runtime.windows.targets\" target=\"buildTransitive\" />
    <file src=\"${EMGU_WINDOWS_GPU_BUNDLE_DIR}/gpu-build.json\" target=\"docs\" />
    <file src=\"${EMGU_WINDOWS_GPU_BUNDLE_DIR}/licenses/LiteRT.txt\" target=\"docs/licenses\" />")
  ENDIF()
  SET(EMGU_LITERT_WINDOWS_NUGET_DEPENDENCY "
    <dependencies>
	    ${EMGU_LITERT_WINDOWS_NUGET_DEPENDENCY}
		<dependency id=\"${EMGU_LITERT_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
    </dependencies>")

  SET(EMGU_TFLITE_WINDOWS_NUGET_FILE_LIST "${EMGU_TFLITE_WINDOWS_NUGET_FILE_LIST}
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"README.md\" target=\"docs\\\" />")
  SET(EMGU_TFLITE_WINDOWS_NUGET_DEPENDENCY "
    <dependencies>
		<dependency id=\"${EMGU_LITERT_WINDOWS_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
    </dependencies>")

  IF(HAVE_WINDOWS_LITERT_LM)
    SET(EMGU_LITERT_LM_WINDOWS_NUGET_FILE_LIST "${EMGU_LITERT_LM_WINDOWS_NUGET_FILE_LIST}
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"README.md\" target=\"docs\\\" />")
    SET(EMGU_LITERT_LM_WINDOWS_NUGET_DEPENDENCY "
      <dependencies>
		<dependency id=\"${EMGU_LITERT_WINDOWS_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
      </dependencies>")
  ENDIF()
ENDIF()

# The macOS packages need libLiteRt.dylib: it is the base package's only file, and libtfliteextern.dylib and
# liblitert-lm.dylib link against it.
SET(HAVE_MACOS_LITERT OFF)
IF(HAVE_OSX_LITE)
  IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/osx/native/libLiteRt.dylib")
    SET(HAVE_MACOS_LITERT ON)
  ELSE()
    MESSAGE(WARNING "lib/runtimes/osx/native/libLiteRt.dylib not found: no macOS nuget packages. Build the macOS natives with platforms/macos/bazel_build_macos_fat.")
  ENDIF()
ENDIF()

IF(HAVE_MACOS_LITERT)
  # LiteRT's own runtime (built by platforms/macos/bazel_build_macos_fat, universal), which contains TensorFlow Lite:
  # P/Invoked directly by the Emgu.LiteRT classes.
  SET(EMGU_LITERT_MACOS_NUGET_FILE_LIST "
    <file src=\"..\\..\\..\\lib\\runtimes\\osx\\native\\libLiteRt.dylib\" target=\"runtimes\\osx\\native\" />
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />")
  SET(EMGU_LITERT_MACOS_NUGET_DEPENDENCY "
    <dependencies>
		<dependency id=\"${EMGU_LITERT_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
    </dependencies>")	
  # libtfliteextern.dylib (universal), the TensorFlow Lite Interpreter wrapper over libLiteRt.dylib, in its own package.
  # Like the Ubuntu one, it also depends on the managed Emgu.TF.Lite, so an app needs only this package.
  SET(EMGU_TFLITE_MACOS_NUGET_FILE_LIST "
    <file src=\"..\\..\\..\\lib\\runtimes\\osx\\native\\libtfliteextern.dylib\" target=\"runtimes\\osx\\native\" />
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"README.md\" target=\"docs\\\" />")
  SET(EMGU_TFLITE_MACOS_NUGET_DEPENDENCY "
    <dependencies>
		<dependency id=\"${EMGU_LITERT_MACOS_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
		<dependency id=\"${EMGU_TFLITE_NUGET_ID}\" version=\"${EMGU_TFLITE_PACKAGE_VERSION}\" />
    </dependencies>")
  # LiteRT-LM's C API (built by platforms/macos/bazel_build_macos_fat, Apple Silicon only), P/Invoked directly by
  # the Emgu.LiteRT.LM classes (since v0.21.0 with no libGemmaModelConstraintProvider.dylib; Dawn loads without it
  # and ships with the WebGPU accelerator), and libomniextern.dylib (Emgu's C API over LiteRT-LM's OmniEngine:
  # Emgu.LiteRT.LM's speech recognition, text to image and text to speech), in their own package.
  SET(HAVE_MACOS_LITERT_LM OFF)
  IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/osx/native/liblitert-lm.dylib")
    SET(HAVE_MACOS_LITERT_LM ON)
    SET(EMGU_LITERT_LM_MACOS_NUGET_FILE_LIST "
    <file src=\"..\\..\\..\\lib\\runtimes\\osx\\native\\liblitert-lm.dylib\" target=\"runtimes\\osx\\native\" />")
    IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/osx/native/libomniextern.dylib")
      SET(EMGU_LITERT_LM_MACOS_NUGET_FILE_LIST "${EMGU_LITERT_LM_MACOS_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\osx\\native\\libomniextern.dylib\" target=\"runtimes\\osx\\native\" />")
    ENDIF()
    SET(EMGU_LITERT_LM_MACOS_NUGET_FILE_LIST "${EMGU_LITERT_LM_MACOS_NUGET_FILE_LIST}
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"README.md\" target=\"docs\\\" />")
    SET(EMGU_LITERT_LM_MACOS_NUGET_DEPENDENCY "
    <dependencies>
		<dependency id=\"${EMGU_LITERT_MACOS_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
    </dependencies>")
  ENDIF()
  # LiteRT's GPU (Metal) accelerator (a LiteRT-LM prebuilt, copied by platforms/macos/bazel_build_macos
  # darwin_arm64), in its own optional package next to libLiteRt.dylib.
  SET(HAVE_MACOS_LITERT_METAL OFF)
  IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/osx/native/libLiteRtMetalAccelerator.dylib")
    SET(HAVE_MACOS_LITERT_METAL ON)
    SET(EMGU_LITERT_METAL_MACOS_NUGET_FILE_LIST "
    <file src=\"..\\..\\..\\lib\\runtimes\\osx\\native\\libLiteRtMetalAccelerator.dylib\" target=\"runtimes\\osx\\native\" />
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"README.md\" target=\"docs\\\" />")
    SET(EMGU_LITERT_METAL_MACOS_NUGET_DEPENDENCY "
    <dependencies>
		<dependency id=\"${EMGU_LITERT_MACOS_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
    </dependencies>")
  ENDIF()
  # LiteRT's GPU (WebGPU) accelerator and Google's Dawn, which it links (LiteRT-LM prebuilts, arm64 only, copied by
  # platforms/macos/bazel_build_macos darwin_arm64), in their own optional package next to libLiteRt.dylib.
  SET(HAVE_MACOS_LITERT_WEBGPU OFF)
  IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/osx/native/libLiteRtWebGpuAccelerator.dylib" AND EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/osx/native/libwebgpu_dawn.dylib")
    SET(HAVE_MACOS_LITERT_WEBGPU ON)
    SET(EMGU_LITERT_WEBGPU_MACOS_NUGET_FILE_LIST "
    <file src=\"..\\..\\..\\lib\\runtimes\\osx\\native\\libLiteRtWebGpuAccelerator.dylib\" target=\"runtimes\\osx\\native\" />
    <file src=\"..\\..\\..\\lib\\runtimes\\osx\\native\\libwebgpu_dawn.dylib\" target=\"runtimes\\osx\\native\" />
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"README.md\" target=\"docs\\\" />")
    SET(EMGU_LITERT_WEBGPU_MACOS_NUGET_DEPENDENCY "
    <dependencies>
		<dependency id=\"${EMGU_LITERT_MACOS_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
    </dependencies>")
  ENDIF()
ENDIF()

IF (HAVE_UBUNTU_X86_64_LITE OR HAVE_UBUNTU_ARM64_LITE)
  # liblitert-lm.so/libGemmaModelConstraintProvider.so/libomniextern.so/libwebgpu_dawn.so (when present) are excluded from this package's
  # *.so glob - they ship in ${EMGU_LITERT_LM_UBUNTU_NUGET_ID} instead, see below - and so is libtfliteextern.so, which
  # ships in ${EMGU_TFLITE_UBUNTU_NUGET_ID}.
  IF (HAVE_UBUNTU_X86_64_LITE)
    SET(EMGU_LITERT_UBUNTU_NUGET_FILE_LIST "${EMGU_LITERT_UBUNTU_NUGET_FILE_LIST}
      <file src=\"..\\..\\..\\lib\\runtimes\\ubuntu-x64\\native\\*.so\" exclude=\"..\\..\\..\\lib\\runtimes\\ubuntu-x64\\native\\liblitert-lm.so;..\\..\\..\\lib\\runtimes\\ubuntu-x64\\native\\libGemmaModelConstraintProvider.so;..\\..\\..\\lib\\runtimes\\ubuntu-x64\\native\\libomniextern.so;..\\..\\..\\lib\\runtimes\\ubuntu-x64\\native\\libwebgpu_dawn.so;..\\..\\..\\lib\\runtimes\\ubuntu-x64\\native\\libtfliteextern.so\" target=\"runtimes\\linux-x64\\native\" />")
    SET(EMGU_TFLITE_UBUNTU_NUGET_FILE_LIST "${EMGU_TFLITE_UBUNTU_NUGET_FILE_LIST}
      <file src=\"..\\..\\..\\lib\\runtimes\\ubuntu-x64\\native\\libtfliteextern.so\" target=\"runtimes\\linux-x64\\native\" />")
  ENDIF()
  IF (HAVE_UBUNTU_ARM64_LITE)
    SET(EMGU_LITERT_UBUNTU_NUGET_FILE_LIST "${EMGU_LITERT_UBUNTU_NUGET_FILE_LIST}
      <file src=\"..\\..\\..\\lib\\runtimes\\ubuntu-arm64\\native\\*.so\" exclude=\"..\\..\\..\\lib\\runtimes\\ubuntu-arm64\\native\\liblitert-lm.so;..\\..\\..\\lib\\runtimes\\ubuntu-arm64\\native\\libGemmaModelConstraintProvider.so;..\\..\\..\\lib\\runtimes\\ubuntu-arm64\\native\\libomniextern.so;..\\..\\..\\lib\\runtimes\\ubuntu-arm64\\native\\libwebgpu_dawn.so;..\\..\\..\\lib\\runtimes\\ubuntu-arm64\\native\\libtfliteextern.so\" target=\"runtimes\\linux-arm64\\native\" />")
    SET(EMGU_TFLITE_UBUNTU_NUGET_FILE_LIST "${EMGU_TFLITE_UBUNTU_NUGET_FILE_LIST}
      <file src=\"..\\..\\..\\lib\\runtimes\\ubuntu-arm64\\native\\libtfliteextern.so\" target=\"runtimes\\linux-arm64\\native\" />")
  ENDIF()
  SET(EMGU_LITERT_UBUNTU_NUGET_FILE_LIST "${EMGU_LITERT_UBUNTU_NUGET_FILE_LIST}
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"${EMGU_LITERT_UBUNTU_NUGET_ID}.props\" target=\"build\" />")
  SET(EMGU_LITERT_UBUNTU_NUGET_DEPENDENCY "${EMGU_LITERT_UBUNTU_NUGET_DEPENDENCY}
    <dependencies>
		<dependency id=\"${EMGU_LITERT_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
    </dependencies>")
  SET(EMGU_TFLITE_UBUNTU_NUGET_FILE_LIST "${EMGU_TFLITE_UBUNTU_NUGET_FILE_LIST}
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"README.md\" target=\"docs\\\" />
	<file src=\"${EMGU_TFLITE_UBUNTU_NUGET_ID}.props\" target=\"build\" />")
  # Also depends on the managed Emgu.TF.Lite, as the earlier Emgu.TF.Lite.runtime.ubuntu.24.04-x64 versions on nuget.org
  # did, so an app that only references this package keeps getting it.
  SET(EMGU_TFLITE_UBUNTU_NUGET_DEPENDENCY "
    <dependencies>
		<dependency id=\"${EMGU_LITERT_UBUNTU_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
		<dependency id=\"${EMGU_TFLITE_NUGET_ID}\" version=\"${EMGU_TFLITE_PACKAGE_VERSION}\" />
    </dependencies>")
ENDIF()

# Emgu.LiteRT.LM.runtime.ubuntu: liblitert-lm.so (LiteRT-LM's C API, built by
# platforms/ubuntu/{24.04,26.04}/bazel_build_litert) plus the prebuilt libwebgpu_dawn.so (since LiteRT-LM v0.19.0) it
# depends on; since v0.21.0 no libGemmaModelConstraintProvider.so (constrained decoding is built into liblitert-lm.so). Optional - guarded on EXISTS the same way the macOS packaging treats liblitert-lm.dylib,
# so a build that didn't produce it doesn't fail to pack an empty package.
IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/ubuntu-x64/native/liblitert-lm.so")
  SET(EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST "${EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\ubuntu-x64\\native\\liblitert-lm.so\" target=\"runtimes\\linux-x64\\native\" />
    <file src=\"..\\..\\..\\lib\\runtimes\\ubuntu-x64\\native\\libwebgpu_dawn.so\" target=\"runtimes\\linux-x64\\native\" />")
ENDIF()
IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/ubuntu-x64/native/libomniextern.so")
  SET(EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST "${EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\ubuntu-x64\\native\\libomniextern.so\" target=\"runtimes\\linux-x64\\native\" />")
ENDIF()
IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/ubuntu-arm64/native/liblitert-lm.so")
  SET(EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST "${EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\ubuntu-arm64\\native\\liblitert-lm.so\" target=\"runtimes\\linux-arm64\\native\" />
    <file src=\"..\\..\\..\\lib\\runtimes\\ubuntu-arm64\\native\\libwebgpu_dawn.so\" target=\"runtimes\\linux-arm64\\native\" />")
ENDIF()
IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/ubuntu-arm64/native/libomniextern.so")
  SET(EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST "${EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\ubuntu-arm64\\native\\libomniextern.so\" target=\"runtimes\\linux-arm64\\native\" />")
ENDIF()
IF(NOT "${EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST}" STREQUAL "")
  SET(EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST "${EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST}
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"${EMGU_LITERT_LM_UBUNTU_NUGET_ID}.props\" target=\"build\" />")
  SET(EMGU_LITERT_LM_UBUNTU_NUGET_DEPENDENCY "${EMGU_LITERT_LM_UBUNTU_NUGET_DEPENDENCY}
    <dependencies>
		<dependency id=\"${EMGU_LITERT_UBUNTU_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
    </dependencies>")
ENDIF()

IF (HAVE_LINUX_ARM_LITE OR HAVE_LINUX_ARM64_LITE)
  SET(EMGUTF_LITE_DEBIAN_NUGET_DEPENDENCY "${EMGUTF_LITE_DEBIAN_NUGET_DEPENDENCY}
    <dependencies>
		<dependency id=\"${EMGU_LITERT_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
    </dependencies>")	
	
  # libtfliteextern.so (the TensorFlow Lite Interpreter C API wrapper Emgu.TF.Lite P/Invokes) is packaged
  # separately from libLiteRt.so, as on Ubuntu (${EMGU_TFLITE_UBUNTU_NUGET_ID}) and Windows: see the
  # Emgu.TF.Lite.runtime.debian-<release>-<arch> block below.
  IF(HAVE_LINUX_ARM_LITE)
    SET(EMGU_LITERT_DEBIAN_ARM_NUGET_ID "${EMGU_LITERT_NUGET_ID}.runtime.${EMGU_LITERT_DEBIAN_ID_ARM}")
    SET(EMGU_LITERT_DEBIAN_ARM_NUGET_TITLE "Native ARM runtime of Emgu TF Lite for Debian (including Raspberry Pi OS)")
    SET(EMGU_LITERT_DEBIAN_ARM_NUGET_FILE_LIST "${EMGU_LITERT_DEBIAN_ARM_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM}\\native\\*.so\" exclude=\"..\\..\\..\\lib\\runtimes\\${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM}\\native\\libtfliteextern.so\" target=\"runtimes\\${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM}\\native\" />
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"${EMGU_LITERT_DEBIAN_ARM_NUGET_ID}.props\" target=\"build\" />")
  ENDIF()

  IF(HAVE_LINUX_ARM64_LITE)
    # LiteRT-LM's libraries (when present) are excluded from this package's *.so glob - they ship in
    # ${EMGU_LITERT_LM_DEBIAN_ARM64_NUGET_ID} instead, see below - and so is libtfliteextern.so, which ships in
    # ${EMGU_TFLITE_DEBIAN_ARM64_NUGET_ID}.
    SET(EMGU_LITERT_DEBIAN_ARM64_NUGET_ID "${EMGU_LITERT_NUGET_ID}.runtime.${EMGU_LITERT_DEBIAN_ID_ARM64}")
    SET(EMGU_LITERT_DEBIAN_ARM64_NUGET_TITLE "Native ARM64 runtime of Emgu TF Lite for Debian (including Raspberry Pi OS)")
    SET(EMGU_LITERT_DEBIAN_ARM64_NUGET_FILE_LIST "${EMGU_LITERT_DEBIAN_ARM64_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64}\\native\\*.so\" exclude=\"..\\..\\..\\lib\\runtimes\\${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64}\\native\\liblitert-lm.so;..\\..\\..\\lib\\runtimes\\${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64}\\native\\libGemmaModelConstraintProvider.so;..\\..\\..\\lib\\runtimes\\${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64}\\native\\libomniextern.so;..\\..\\..\\lib\\runtimes\\${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64}\\native\\libwebgpu_dawn.so;..\\..\\..\\lib\\runtimes\\${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64}\\native\\libtfliteextern.so\" target=\"runtimes\\${NUGET_NATIVE_PLATFORM_ID_DEBIAN_ARM64}\\native\" />
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"${EMGU_LITERT_DEBIAN_ARM64_NUGET_ID}.props\" target=\"build\" />")
  ENDIF()
ENDIF()

# Emgu.TF.Lite.runtime.debian-<release>-<arch>: libtfliteextern.so, as Emgu.TF.Lite.runtime.ubuntu.<version>-<arch>.
# TFLite-versioned, and depends on the managed Emgu.TF.Lite and, when libLiteRt.so is there, on the base Debian package:
# the Bazel build's libtfliteextern.so links libLiteRt.so (which contains TensorFlow Lite), while cmake_build_tflite's
# links TensorFlow Lite in statically.
FOREACH(DEBIAN_LITE_ARCH "arm" "arm64")
  STRING(TOUPPER "${DEBIAN_LITE_ARCH}" DEBIAN_LITE_ARCH_UPPER)
  SET(EMGU_TFLITE_DEBIAN_${DEBIAN_LITE_ARCH_UPPER}_NUGET_ID "${EMGU_TFLITE_NUGET_ID}.runtime.${EMGU_LITERT_DEBIAN_ID_${DEBIAN_LITE_ARCH_UPPER}}")
  SET(EMGU_TFLITE_DEBIAN_${DEBIAN_LITE_ARCH_UPPER}_NUGET_TITLE "Native ${DEBIAN_LITE_ARCH_UPPER} runtime (tfliteextern) of Emgu TF Lite for Debian (including Raspberry Pi OS)")
  IF(HAVE_LINUX_${DEBIAN_LITE_ARCH_UPPER}_LITE)
    SET(EMGU_TFLITE_DEBIAN_${DEBIAN_LITE_ARCH_UPPER}_NUGET_FILE_LIST "
    <file src=\"..\\..\\..\\lib\\runtimes\\linux-${DEBIAN_LITE_ARCH}\\native\\libtfliteextern.so\" target=\"runtimes\\linux-${DEBIAN_LITE_ARCH}\\native\" />
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"README.md\" target=\"docs\\\" />
	<file src=\"${EMGU_TFLITE_DEBIAN_${DEBIAN_LITE_ARCH_UPPER}_NUGET_ID}.props\" target=\"build\" />")
    SET(EMGU_TFLITE_DEBIAN_DEPENDENCY_LITERT "")
    IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/linux-${DEBIAN_LITE_ARCH}/native/libLiteRt.so")
      SET(EMGU_TFLITE_DEBIAN_DEPENDENCY_LITERT "
		<dependency id=\"${EMGU_LITERT_DEBIAN_${DEBIAN_LITE_ARCH_UPPER}_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />")
    ENDIF()
    SET(EMGU_TFLITE_DEBIAN_${DEBIAN_LITE_ARCH_UPPER}_NUGET_DEPENDENCY "
    <dependencies>${EMGU_TFLITE_DEBIAN_DEPENDENCY_LITERT}
		<dependency id=\"${EMGU_TFLITE_NUGET_ID}\" version=\"${EMGU_TFLITE_PACKAGE_VERSION}\" />
    </dependencies>")
  ENDIF()
ENDFOREACH()

# Emgu.LiteRT.LM.runtime.debian-<release>-arm64: liblitert-lm.so and libomniextern.so from
# platforms/debian/<release>/bazel_build_litert, as Emgu.LiteRT.LM.runtime.ubuntu-* above. By default they are built
# without LiteRT-LM's prebuilt libwebgpu_dawn.so (it needs AES, so not a Raspberry Pi 4; since v0.21.0 there is no
# prebuilt libGemmaModelConstraintProvider.so); a LITERT_LM_PREBUILTS=1 build has it, so each file is guarded on EXISTS.
SET(EMGU_LITERT_LM_DEBIAN_ARM64_NUGET_ID "${EMGU_LITERT_NUGET_ID}.LM.runtime.${EMGU_LITERT_DEBIAN_ID_ARM64}")
SET(EMGU_LITERT_LM_DEBIAN_ARM64_NUGET_TITLE "Native ARM64 runtime (liblitert-lm) of ${EMGU_LITERT_NUGET_TITLE} for Debian (including Raspberry Pi OS)")
IF(HAVE_LINUX_ARM64_LITE AND EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/linux-arm64/native/liblitert-lm.so")
  FOREACH(LM_LIB liblitert-lm libomniextern libwebgpu_dawn)
    IF(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/lib/runtimes/linux-arm64/native/${LM_LIB}.so")
      SET(EMGU_LITERT_LM_DEBIAN_ARM64_NUGET_FILE_LIST "${EMGU_LITERT_LM_DEBIAN_ARM64_NUGET_FILE_LIST}
    <file src=\"..\\..\\..\\lib\\runtimes\\linux-arm64\\native\\${LM_LIB}.so\" target=\"runtimes\\linux-arm64\\native\" />")
    ENDIF()
  ENDFOREACH()
  SET(EMGU_LITERT_LM_DEBIAN_ARM64_NUGET_FILE_LIST "${EMGU_LITERT_LM_DEBIAN_ARM64_NUGET_FILE_LIST}
	<file src=\"..\\..\\..\\miscellaneous\\nuget_icon.png\" target=\"icon.png\" />
	<file src=\"..\\..\\..\\${EMGU_LITERT_LICENSE_FILE}\" target=\"\" />
	<file src=\"${EMGU_LITERT_LM_DEBIAN_ARM64_NUGET_ID}.props\" target=\"build\" />")
  SET(EMGU_LITERT_LM_DEBIAN_ARM64_NUGET_DEPENDENCY "
    <dependencies>
		<dependency id=\"${EMGU_LITERT_DEBIAN_ARM64_NUGET_ID}\" version=\"${CPACK_PACKAGE_DEPENDENCY_VERSION}\" />
    </dependencies>")
ENDIF()

IF (HAVE_WINDESKTOP_X64_LITE)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/${EMGU_WINDOWS_MSVCRT_X64_NUGET_ID}.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/${EMGU_WINDOWS_MSVCRT_X64_NUGET_ID}/Package.nuspec)
ENDIF()

IF (HAVE_WINDESKTOP_X86_LITE)
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/${EMGU_WINDOWS_MSVCRT_X86_NUGET_ID}.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/${EMGU_WINDOWS_MSVCRT_X86_NUGET_ID}/Package.nuspec)    
ENDIF()

# Emgu.TF.Lite: the TensorFlow Lite Interpreter API wrapper, its
# own nuget package (depends on Emgu.LiteRT.Util - see its csproj's ProjectReference). The
# signing targets in EMGUTF_LITE_POST_PROCESS_* only refer to $(AssemblyName)/$(PackageId), so
# they are reused as-is for every self-packing project below.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite/NetStandard/docs/README.md)

# Emgu.LiteRT.Util: the shared UnmanagedObject/Toolbox base both Emgu.TF.Lite and Emgu.LiteRT
# depend on. Its own nuget package too, with no managed dependencies of its own.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Util.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Util/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Util/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Util/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Util.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Util/NetStandard/docs/README.md)

# Emgu.LiteRT: the C# wrapper of LiteRT's own runtime C API (libLiteRt). Its own nuget package
# depends on Emgu.LiteRT.Util (its UnmanagedObject-derived types need it to compile); it has no
# code dependency on Emgu.TF.Lite, which is a fully independent package.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT/NetStandard/docs/README.md)

# Emgu.LiteRT.LM: the C# wrapper of LiteRT-LM's C API (liblitert-lm). Its own nuget package,
# depending on Emgu.LiteRT.Util only.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM/NetStandard/docs/README.md)

# Emgu.LiteRT.LM.Models: ready-to-use language models (download + chat). Its own nuget package, depending on
# Emgu.LiteRT.LM and Emgu.LiteRT.Util.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Models.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Models/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Models/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Models/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Models.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Models/NetStandard/docs/README.md)

# Emgu.LiteRT.LM.Extensions.AI: Microsoft.Extensions.AI IChatClient for the language models. Its own nuget package,
# depending on Emgu.LiteRT.LM.Models, Emgu.LiteRT.LM and Microsoft.Extensions.AI.Abstractions.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Extensions.AI.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Extensions.AI/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Extensions.AI/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Extensions.AI/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Extensions.AI.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Extensions.AI/NetStandard/docs/README.md)

# Emgu.LiteRT.LM.Agents: ready-made tools for chat agents (Microsoft.Extensions.AI functions). Its own nuget package,
# depending only on Microsoft.Extensions.AI.Abstractions.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Agents.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Agents.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents/NetStandard/docs/README.md)

# Emgu.LiteRT.LM.Server: an OpenAI-compatible HTTP server for any IChatClient. Its own nuget package, depending on
# Microsoft.Extensions.AI.Abstractions only.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Server.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Server/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Server/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Server/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Server.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Server/NetStandard/docs/README.md)

# Emgu.LiteRT.LM.Agents.Mcp: Model Context Protocol tool servers as agent tools. Its own nuget package, depending on Emgu.LiteRT.LM.Agents and
# ModelContextProtocol.Core.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Agents.Mcp.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.Mcp/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.Mcp/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.Mcp/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Agents.Mcp.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.Mcp/NetStandard/docs/README.md)

# Emgu.LiteRT.LM.Agents.Documents: documents read for a chat agent, and the search over saved passages. Its own nuget package, depending on
# Emgu.LiteRT.LM.Agents and PdfPig.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Agents.Documents.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.Documents/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.Documents/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.Documents/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Agents.Documents.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.Documents/NetStandard/docs/README.md)

# Emgu.LiteRT.LM.Chat: the conversation logic of a chat, without UI. Its own nuget package, depending on
# Emgu.LiteRT.LM.Extensions.AI, Emgu.LiteRT.LM.Models and Microsoft.Extensions.AI.Abstractions.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Chat.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Chat/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Chat/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Chat/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Chat.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Chat/NetStandard/docs/README.md)

# Emgu.LiteRT.LM.Chat.Sqlite: saved chats in a SQLite database. Its own nuget package, depending on Emgu.LiteRT.LM.Chat
# and sqlite-net-pcl (so Emgu.LiteRT.LM.Chat itself has no SQLite dependency).
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Chat.Sqlite.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Chat.Sqlite/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Chat.Sqlite/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Chat.Sqlite/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Chat.Sqlite.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Chat.Sqlite/NetStandard/docs/README.md)

# Emgu.LiteRT.LM.Maui: a MAUI chat control built with XAML templates. Its own nuget package (Android, iOS, Mac Catalyst,
# Windows), depending on Emgu.LiteRT.LM.Chat and Microsoft.Maui.Controls; no native runtime dependency.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui/Maui/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui/Maui/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui/Maui/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui/Maui/docs/README.md)

# Emgu.LiteRT.LM.Maui.Documents: ChatPage's DocumentsFeature. Its own nuget package, depending on Emgu.LiteRT.LM.Maui and
# Emgu.LiteRT.LM.Agents.Documents (PdfPig).
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Documents.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Documents/Maui/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Documents/Maui/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Documents/Maui/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Documents.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Documents/Maui/docs/README.md)

# Emgu.LiteRT.LM.Maui.Mcp: ChatPage's McpFeature. Its own nuget package, depending on Emgu.LiteRT.LM.Maui and
# Emgu.LiteRT.LM.Agents.Mcp (the MCP SDK).
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Mcp.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Mcp/Maui/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Mcp/Maui/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Mcp/Maui/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Mcp.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Mcp/Maui/docs/README.md)

# Emgu.LiteRT.LM.Maui.OpenAI: ChatPage's ServerFeature. Its own nuget package, depending on Emgu.LiteRT.LM.Maui and
# Microsoft.Extensions.AI.OpenAI (the OpenAI SDK).
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.OpenAI.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.OpenAI/Maui/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.OpenAI/Maui/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.OpenAI/Maui/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.OpenAI.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.OpenAI/Maui/docs/README.md)

# Emgu.LiteRT.LM.Maui.Claude: ChatPage's ClaudeFeature. Its own nuget package, depending on Emgu.LiteRT.LM.Maui and
# Anthropic (the Claude SDK for C#).
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Claude.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Claude/Maui/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Claude/Maui/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Claude/Maui/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Claude.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Claude/Maui/docs/README.md)

# Emgu.LiteRT.LM.Maui.Apple: ChatPage's AppleIntelligenceFeature. Its own nuget package, depending on Emgu.LiteRT.LM.Maui and
# Microsoft.Maui.Essentials.AI (Apple's Foundation Models as an IChatClient).
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Apple.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Apple/Maui/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Apple/Maui/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Apple/Maui/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Apple.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Apple/Maui/docs/README.md)

# Emgu.LiteRT.LM.Maui.Images: ChatPage's ImageFeature. Its own nuget package, depending on Emgu.LiteRT.LM.Maui and
# Emgu.LiteRT.Models (Z-Image-Turbo).
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Images.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Images/Maui/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Images/Maui/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Images/Maui/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.Images.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.Images/Maui/docs/README.md)

# Emgu.LiteRT.LM.Maui.CV: ChatPage's CameraFeature and ExerciseFeature. Its own nuget package, depending on Emgu.LiteRT.LM.Maui,
# Emgu.LiteRT.LM.Agents.CV, Emgu.LiteRT.Models.CV and Emgu.LiteRT.Models.CV.Maui (Emgu CV).
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.CV.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.CV/Maui/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.CV/Maui/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.CV/Maui/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Maui.CV.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Maui.CV/Maui/docs/README.md)

# Emgu.TF.Lite.ImageIO: NativeImageIO/JpegData (renamed from Emgu.Models, then Emgu.LiteRT.ImageIO).
# Its own nuget package, depending on Emgu.LiteRT.Util (Annotation) and Emgu.TF.Lite
# (Emgu.TF.Lite.Toolbox's native pixel-conversion P/Invokes).
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.ImageIO.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite.ImageIO/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite.ImageIO/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite.ImageIO/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.ImageIO.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite.ImageIO/NetStandard/docs/README.md)

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.Models.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite.Models/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite.Models/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite.Models/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.Models.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.TF.Lite.Models/NetStandard/docs/README.md)

# Emgu.LiteRT.Models: the same image models on LiteRT's CompiledModel API. Its own nuget package, depending on
# Emgu.LiteRT, Emgu.LiteRT.Util and Emgu.TF.Lite.ImageIO.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Models.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Models.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models/NetStandard/docs/README.md)

# Emgu.LiteRT.Models.CV: the vision models that take Emgu CV images (YOLOX, PicoDet, D-FINE, COCO SSD, MediaPipe hands and
# pose, Mat input for the Interpreter-based MobileNet/Inception). Its own nuget package, depending on Emgu CV (managed),
# Emgu.LiteRT.Models and Emgu.TF.Lite.Models.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Models.CV.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models.CV/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models.CV/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models.CV/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Models.CV.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models.CV/NetStandard/docs/README.md)

# Emgu.LiteRT.Models.CV.Maui: the live camera for the Emgu.LiteRT.Models.CV detectors in a MAUI app (LiveCamera, LiveCameraPreview).
# Its own nuget package (Android, iOS, Mac Catalyst, Windows), depending on Emgu CV's MAUI runtime and Microsoft.Maui.Controls.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Models.CV.Maui.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models.CV.Maui/Maui/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models.CV.Maui/Maui/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models.CV.Maui/Maui/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Models.CV.Maui.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Models.CV.Maui/Maui/docs/README.md)

# Emgu.LiteRT.LM.Agents.CV: visual agents for Emgu.LiteRT.LM.Agents' camera monitors on the Emgu.LiteRT.Models.CV detectors. Its own nuget package,
# depending on Emgu.LiteRT.LM.Agents and Emgu.LiteRT.Models.CV, versioned with the LiteRT-LM packages.
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Agents.CV.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.CV/NetStandard/Directory.Build.props)
IF(EMGU_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignBinary.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.CV/NetStandard/SignBinary.Targets)
ENDIF()
IF(EMGU_NUGET_SIGN_FOUND AND WIN32)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/SignPkg.Targets.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.CV/NetStandard/SignPkg.Targets)
ENDIF()
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.Agents.CV.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.LM.Agents.CV/NetStandard/docs/README.md)

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.windows.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.runtime.windows/Package.nuspec)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.windows.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.runtime.windows/README.md)

IF(HAVE_WINDOWS_LITERT_GPU)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.WebGPU.runtime.windows.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.WebGPU.runtime.windows/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.WebGPU.runtime.windows.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.WebGPU.runtime.windows/README.md)
ENDIF()

IF(HAVE_WINDOWS_CUDART_12)
  # NVIDIA's CUDA EULA (the toolkit's LICENSE, no extension: nuget can't rename it in the nuspec), as Emgu CV ships it.
  CONFIGURE_FILE("${EMGU_CUDA_12_ROOT}/LICENSE" ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.windows.cuda.rt/CUDA_EULA.txt COPYONLY)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.runtime.windows.cuda.rt.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.windows.cuda.rt/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.runtime.windows.cuda.rt.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.windows.cuda.rt/README.md)
ENDIF()
IF(HAVE_WINDOWS_TENSORRT_RTX)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.runtime.windows.tensorrt.rtx.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.windows.tensorrt.rtx/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.runtime.windows.tensorrt.rtx.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.windows.tensorrt.rtx/README.md)
ENDIF()
IF(HAVE_LINUX_CUDART_12)
  # NVIDIA's CUDA EULA, from the toolkit (EULA.txt), as the Windows package ships it.
  CONFIGURE_FILE("${EMGU_CUDA_12_LINUX_ROOT}/EULA.txt" ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.linux.cuda.rt/CUDA_EULA.txt COPYONLY)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.runtime.linux.cuda.rt.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.linux.cuda.rt/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.runtime.linux.cuda.rt.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.linux.cuda.rt/README.md)
ENDIF()
IF(HAVE_LINUX_TENSORRT_RTX)
  # NVIDIA's license agreement for TensorRT for RTX (all platforms): the copy the Windows package ships.
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.windows.tensorrt.rtx/LICENSE.txt ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.linux.tensorrt.rtx/LICENSE.txt COPYONLY)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.runtime.linux.tensorrt.rtx.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.linux.tensorrt.rtx/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.runtime.linux.tensorrt.rtx.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.runtime.linux.tensorrt.rtx/README.md)
ENDIF()
IF(HAVE_UBUNTU_LITERT_NVIDIA)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/UseRidGraph.props.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.NVIDIA.runtime.ubuntu/${EMGU_LITERT_NVIDIA_UBUNTU_NUGET_ID}.props)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.NVIDIA.runtime.ubuntu.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.NVIDIA.runtime.ubuntu/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.NVIDIA.runtime.ubuntu.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.NVIDIA.runtime.ubuntu/README.md)
ENDIF()
IF(HAVE_WINDOWS_LITERT_NVIDIA)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.NVIDIA.runtime.windows.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.NVIDIA.runtime.windows/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.NVIDIA.runtime.windows.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.NVIDIA.runtime.windows/README.md)
ENDIF()

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.runtime.windows.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.TF.Lite.runtime.windows/Package.nuspec)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.runtime.windows.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.TF.Lite.runtime.windows/README.md)

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.windows.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.LM.runtime.windows/Package.nuspec)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.windows.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.LM.runtime.windows/README.md)

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.macos.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.runtime.macos/Package.nuspec)
IF(HAVE_MACOS_LITERT)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.runtime.macos.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.TF.Lite.runtime.macos/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.runtime.macos.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.TF.Lite.runtime.macos/README.md)
ENDIF()
IF(HAVE_MACOS_LITERT_LM)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.macos.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.LM.runtime.macos/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.macos.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.LM.runtime.macos/README.md)
ENDIF()
IF(HAVE_MACOS_LITERT_METAL)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Metal.runtime.macos.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.Metal.runtime.macos/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.Metal.runtime.macos.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.Metal.runtime.macos/README.md)
ENDIF()
IF(HAVE_MACOS_LITERT_WEBGPU)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.WebGPU.runtime.macos.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.WebGPU.runtime.macos/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.WebGPU.runtime.macos.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.WebGPU.runtime.macos/README.md)
ENDIF()

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.ubuntu.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.runtime.ubuntu/Package.nuspec)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.ubuntu.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.LM.runtime.ubuntu/Package.nuspec)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.runtime.ubuntu.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.TF.Lite.runtime.ubuntu/Package.nuspec)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.runtime.ubuntu.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.TF.Lite.runtime.ubuntu/README.md)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.debian-arm.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.runtime.debian-arm/Package.nuspec)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.runtime.debian-arm64.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.runtime.debian-arm64/Package.nuspec)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.LiteRT.LM.runtime.debian-arm64.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.LiteRT.LM.runtime.debian-arm64/Package.nuspec)
FOREACH(DEBIAN_LITE_ARCH "arm" "arm64")
  STRING(TOUPPER "${DEBIAN_LITE_ARCH}" DEBIAN_LITE_ARCH_UPPER)
  SET(DEBIAN_LITE_RELEASE_ARCH_ID "${EMGU_LITERT_DEBIAN_ID_${DEBIAN_LITE_ARCH_UPPER}}")
  SET(EMGU_TFLITE_DEBIAN_NUGET_ID "${EMGU_TFLITE_DEBIAN_${DEBIAN_LITE_ARCH_UPPER}_NUGET_ID}")
  SET(EMGU_TFLITE_DEBIAN_NUGET_TITLE "${EMGU_TFLITE_DEBIAN_${DEBIAN_LITE_ARCH_UPPER}_NUGET_TITLE}")
  SET(EMGU_TFLITE_DEBIAN_NUGET_DEPENDENCY "${EMGU_TFLITE_DEBIAN_${DEBIAN_LITE_ARCH_UPPER}_NUGET_DEPENDENCY}")
  SET(EMGU_TFLITE_DEBIAN_NUGET_FILE_LIST "${EMGU_TFLITE_DEBIAN_${DEBIAN_LITE_ARCH_UPPER}_NUGET_FILE_LIST}")
  SET(EMGU_LITERT_DEBIAN_NUGET_ID_FOR_TFLITE "${EMGU_LITERT_DEBIAN_${DEBIAN_LITE_ARCH_UPPER}_NUGET_ID}")
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.runtime.debian.Package.nuspec.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.TF.Lite.runtime.debian-${DEBIAN_LITE_ARCH}/Package.nuspec)
  CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.runtime.debian.Package.README.md.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/Emgu.TF.Lite.runtime.debian-${DEBIAN_LITE_ARCH}/README.md)
ENDFOREACH()

# Each Linux package's build/<id>.props turns on the full RID graph in the projects that reference it, as Emgu CV's packages
# do. The Ubuntu packages needed it while their files were under the distro RID ubuntu-x64; since 2026-12-15 every Linux
# package uses portable RIDs (linux-x64, linux-arm64, linux-arm): on Ubuntu 26.04, Ubuntu's own .NET 10 (whose graph is
# ubuntu.26.04-x64 -> linux-x64) didn't match ubuntu-x64, so an app built without a runtime identifier found none of
# them (docs/packaging.md). The props stay, harmless, for apps that relied on them.
FOREACH(LINUX_PACKAGE
    "Emgu.LiteRT.runtime.ubuntu|EMGU_LITERT_UBUNTU_NUGET_ID|EMGU_LITERT_UBUNTU_NUGET_FILE_LIST"
    "Emgu.LiteRT.LM.runtime.ubuntu|EMGU_LITERT_LM_UBUNTU_NUGET_ID|EMGU_LITERT_LM_UBUNTU_NUGET_FILE_LIST"
    "Emgu.TF.Lite.runtime.ubuntu|EMGU_TFLITE_UBUNTU_NUGET_ID|EMGU_TFLITE_UBUNTU_NUGET_FILE_LIST"
    "Emgu.LiteRT.runtime.debian-arm|EMGU_LITERT_DEBIAN_ARM_NUGET_ID|EMGU_LITERT_DEBIAN_ARM_NUGET_FILE_LIST"
    "Emgu.LiteRT.runtime.debian-arm64|EMGU_LITERT_DEBIAN_ARM64_NUGET_ID|EMGU_LITERT_DEBIAN_ARM64_NUGET_FILE_LIST"
    "Emgu.LiteRT.LM.runtime.debian-arm64|EMGU_LITERT_LM_DEBIAN_ARM64_NUGET_ID|EMGU_LITERT_LM_DEBIAN_ARM64_NUGET_FILE_LIST"
    "Emgu.TF.Lite.runtime.debian-arm|EMGU_TFLITE_DEBIAN_ARM_NUGET_ID|EMGU_TFLITE_DEBIAN_ARM_NUGET_FILE_LIST"
    "Emgu.TF.Lite.runtime.debian-arm64|EMGU_TFLITE_DEBIAN_ARM64_NUGET_ID|EMGU_TFLITE_DEBIAN_ARM64_NUGET_FILE_LIST")
  STRING(REPLACE "|" ";" LINUX_PACKAGE "${LINUX_PACKAGE}")
  LIST(GET LINUX_PACKAGE 0 LINUX_PACKAGE_FOLDER)
  LIST(GET LINUX_PACKAGE 1 LINUX_PACKAGE_ID_VAR)
  LIST(GET LINUX_PACKAGE 2 LINUX_PACKAGE_FILE_LIST_VAR)
  IF(NOT "${${LINUX_PACKAGE_FILE_LIST_VAR}}" STREQUAL "")
    CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/UseRidGraph.props.in ${CMAKE_CURRENT_SOURCE_DIR}/platforms/nuget/${LINUX_PACKAGE_FOLDER}/${${LINUX_PACKAGE_ID_VAR}}.props)
  ENDIF()
ENDFOREACH()

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.Test.Net.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Test/Emgu.TF.Lite.Test/Emgu.TF.Lite.Test.Net/Directory.Build.props)

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.Inception.Console.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Example/Inception.Console.Lite/Directory.Build.props)

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.CVInterop.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Example/CVInterop.Lite/Directory.Build.props)

CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.HelloWorld.Blazor.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Example/HelloWorld.Blazor/Directory.Build.props)
CONFIGURE_FILE(${CMAKE_CURRENT_SOURCE_DIR}/cmake/Emgu.TF.Lite.CodingAgent.Directory.Build.props.in ${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.Example/CodingAgent/Directory.Build.props)

IF(TARGET_ARCH_64)
  SET(UNMANAGED_CODE_BITNESS "64")
ELSE()
  SET(UNMANAGED_CODE_BITNESS "32")
ENDIF()


# ----------------------------------------------------------------------------
#  Sign the Windows native libraries
# ----------------------------------------------------------------------------
# One target, built before Emgu.LiteRT.Util (every managed project depends on it), so the
# natives are signed before any project copies them into its output or a package. Each file is
# signed only when it isn't already validly signed (EMGU_SIGN_BINARY passes -SkipIfSigned), so
# a rebuild that doesn't replace them signs nothing. This includes Google's prebuilt
# webgpu_dawn.dll, which ships unsigned: only the copies
# in lib/ are signed, never the LiteRT-LM submodule's. The NVIDIA plugins keep LiteRT's .so names
# on Windows; signtool signs them like any PE file (checked 2026-12-16).
IF(WIN32 AND EMGU_SIGN_FOUND AND SIGNTOOL_FOUND)
  SET(EMGU_LITERT_NATIVE_FILES_TO_SIGN
    runtimes/win-x64/native/tfliteextern.dll
    runtimes/win-x64/native/libLiteRt.dll
    runtimes/win-x64/native/liblitert-lm.dll
    runtimes/win-x64/native/libomniextern.dll
    runtimes/win-x64/native/webgpu_dawn.dll
    runtimes/win-x64/nvidia/libLiteRtCompilerPlugin_Nvidia.so
    runtimes/win-x64/nvidia/libLiteRtDispatch_Nvidia.so
    runtimes/win-x86/native/tfliteextern.dll
    runtimes/win-x86/native/libLiteRt.dll)
  ADD_CUSTOM_TARGET(Emgu.LiteRT.SignNative ALL)
  FOREACH(EMGU_LITERT_NATIVE_FILE ${EMGU_LITERT_NATIVE_FILES_TO_SIGN})
    IF(EXISTS "${LIBRARY_OUTPUT_PATH}/${EMGU_LITERT_NATIVE_FILE}")
      EMGU_SIGN_BINARY(Emgu.LiteRT.SignNative "${LIBRARY_OUTPUT_PATH}/${EMGU_LITERT_NATIVE_FILE}")
    ENDIF()
  ENDFOREACH()
ENDIF()

# ----------------------------------------------------------------------------
#  Build the managed dlls of Emgu TF
# ----------------------------------------------------------------------------

ADD_SUBDIRECTORY(Emgu.LiteRT.Util)
IF(HAVE_LITE_BUILD)
  # Emgu.TF.Lite/ - the TensorFlow Lite Interpreter API wrapper. Folder, csproj, AssemblyName,
  # nuget PackageId and C# namespace are all Emgu.TF.Lite again (they briefly diverged, with the
  # folder and then the csproj/AssemblyName/PackageId each renamed to Emgu.LiteRT.Tflite and
  # later moved back).
  ADD_SUBDIRECTORY(Emgu.TF.Lite)
  ADD_SUBDIRECTORY(Emgu.LiteRT)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Models)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Extensions.AI)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Agents)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Agents.Mcp)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Server)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Agents.Documents)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Chat)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Chat.Sqlite)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Maui)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Maui.Documents)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Maui.Mcp)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Maui.OpenAI)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Maui.Claude)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Maui.Apple)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Maui.Images)
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Maui.CV)
  # Emgu.Models/ was renamed to Emgu.LiteRT.ImageIO/ and later to Emgu.TF.Lite.ImageIO/, and made
  # its own project+package (it used to be shared source imported directly into
  # Emgu.LiteRT.Tflite.Models.csproj and CVInterop.Lite.csproj). Depends on Emgu.TF.Lite
  # (Emgu.TF.Lite.Toolbox), so must come after it and stay inside this HAVE_LITE_BUILD block.
  ADD_SUBDIRECTORY(Emgu.TF.Lite.ImageIO)
  ADD_SUBDIRECTORY(Emgu.TF.Lite.Models)
  ADD_SUBDIRECTORY(Emgu.LiteRT.Models)
  ADD_SUBDIRECTORY(Emgu.LiteRT.Models.CV)
  ADD_SUBDIRECTORY(Emgu.LiteRT.Models.CV.Maui)
  # After Emgu.LiteRT.LM.Agents and Emgu.LiteRT.Models.CV, which it depends on.
  ADD_SUBDIRECTORY(Emgu.LiteRT.LM.Agents.CV)
ENDIF()

IF (HAVE_LITE_BUILD)
  ADD_SUBDIRECTORY(platforms)
ENDIF()

#Add MAUI project
ADD_SUBDIRECTORY(Emgu.LiteRT.Runtime)

ADD_SUBDIRECTORY(Emgu.LiteRT.Example)

INSTALL(
  FILES
  "litert/LICENSE"
  DESTINATION "litert"
  COMPONENT emgulitert_source
  )

IF(HAVE_ANDROID_LITE)
  INSTALL(
    DIRECTORY
    ${CMAKE_CURRENT_SOURCE_DIR}/Solution/Android
    DESTINATION Solution
    COMPONENT emgulitert_source
    FILES_MATCHING
    PATTERN "Emgu.LiteRT.Android.sln"
    PATTERN ".git" EXCLUDE
    PATTERN "bin" EXCLUDE
    )
ENDIF()

IF(HAVE_IOS_LITE)
  INSTALL(
    DIRECTORY
    ${CMAKE_CURRENT_SOURCE_DIR}/Solution/iOS
    DESTINATION Solution
    COMPONENT emgulitert_source
    FILES_MATCHING
    PATTERN "Emgu.TF.Lite.iOS.sln"
    PATTERN ".git" EXCLUDE
    PATTERN "bin" EXCLUDE
    )
ENDIF()

IF(HAVE_OSX_LITE)
  INSTALL(
    DIRECTORY
    ${CMAKE_CURRENT_SOURCE_DIR}/Solution/macos
    DESTINATION Solution
    COMPONENT emgulitert_source
    FILES_MATCHING
    PATTERN "Emgu.LiteRT.MacOS.sln"
    PATTERN ".git" EXCLUDE
    PATTERN "bin" EXCLUDE
    )
ENDIF()

IF(HAVE_WINDESKTOP_LITE)
  INSTALL(
    DIRECTORY
    ${CMAKE_CURRENT_SOURCE_DIR}/Solution/Windows.Desktop
    DESTINATION Solution
    COMPONENT emgulitert_source
    FILES_MATCHING
    PATTERN "Emgu.LiteRT.sln"
    PATTERN ".git" EXCLUDE
    PATTERN "bin" EXCLUDE
    )
  INSTALL(
    DIRECTORY
    ${CMAKE_CURRENT_SOURCE_DIR}/Solution/Windows.Desktop
    DESTINATION Solution
    COMPONENT emgulitert_example_source
    FILES_MATCHING 
    PATTERN "Emgu.LiteRT.Example.sln"
    PATTERN ".git" EXCLUDE
    PATTERN "bin" EXCLUDE
    )
ENDIF()

INSTALL(
  FILES
  "${CMAKE_CURRENT_SOURCE_DIR}/Emgu.LiteRT.snk"
  "${CMAKE_CURRENT_SOURCE_DIR}/CommonAssemblyInfo.cs"
  "${CMAKE_CURRENT_SOURCE_DIR}/Directory.Build.props"
  "${CMAKE_CURRENT_SOURCE_DIR}/${LICENSE_FILE_NAME}" #LICENSE
  "${CMAKE_CURRENT_SOURCE_DIR}/${EMGU_LITERT_LICENSE_FILE}" #LICENSE.txt
  DESTINATION .
  COMPONENT emgulitert_source
  )

INSTALL(
  FILES 
  "${CMAKE_CURRENT_SOURCE_DIR}/miscellaneous/nuget_icon.png" 
  DESTINATION "miscellaneous/"
  COMPONENT emgulitert_source)


SET(CPACK_GENERATOR ZIP)
#IF(WIN32 AND (NOT NETFX_CORE))
#  SET(CPACK_GENERATOR NSIS;ZIP)
#ENDIF()
SET(CPACK_ARCHIVE_COMPONENT_INSTALL ON) #enable components install for zip
IF(CPACK_GENERATOR MATCHES "ZIP")
  SET(CPACK_COMPONENTS_ALL_IN_ONE_PACKAGE 1)
ENDIF()
  
# ----------------------------------------------------------------------------
#  The binary files
# ----------------------------------------------------------------------------
INSTALL(
  DIRECTORY
  ${CMAKE_CURRENT_SOURCE_DIR}/lib
  DESTINATION .
  COMPONENT emgulitert_binary
  FILES_MATCHING
  PATTERN "*.dll"
  PATTERN "*.dylib"
  PATTERN "*.so"
  PATTERN "*.so.*"
  PATTERN "*.txt"
  PATTERN "*.xml"
  PATTERN ".git" EXCLUDE
  PATTERN "obj" EXCLUDE
  PATTERN "CMake*" EXCLUDE
  PATTERN "Release" EXCLUDE
  PATTERN "Debug" EXCLUDE
  PATTERN "Build" EXCLUDE
  PATTERN "signed" EXCLUDE
  PATTERN "${PROJECT_NAME}.dir" EXCLUDE
  ) 

set(CPACK_COMPONENTS_ALL
  emgulitert_binary
  emgulitert_source
  emgulitert_example_source
  )

IF (WIN32)
  #SET(CPACK_NSIS_MODIFY_PATH OFF)
  #SET(CPACK_NSIS_INSTALL_ROOT "C:\\\\Emgu")
  
  # ----------------------------------------------------------------------------
  #  Build the documents of Emgu TF
  # ----------------------------------------------------------------------------
  SET(EMGU_LITERT_DOCUMENTATION_BUILD OFF CACHE BOOL "Build Emgu LiteRT Documentation")
  # The documentation is DocFX's web site and PDF (miscellaneous/docfx). Sandcastle's .chm is only built when asked for.
  SET(EMGU_LITERT_SANDCASTLE_BUILD OFF CACHE BOOL "Also build the Sandcastle documentation (.chm) with the Emgu LiteRT Documentation")
  IF(EMGU_LITERT_DOCUMENTATION_BUILD)
    ADD_SUBDIRECTORY(miscellaneous)
  ENDIF()
  
  # ----------------------------------------------------------------------------
  #  Build the package
  # ----------------------------------------------------------------------------
    
  set(CPACK_PACKAGE_EXECUTABLES "" "") #http://public.kitware.com/Bug/view.php?id=7828
  
  #SET(CPACK_NSIS_CONTACT "support@emgu.com")
  
  # Define MUI_TEMP that will be used for uninstalling menulinks
  #SET(CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS "${CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS}\n !insertmacro MUI_STARTMENU_GETFOLDER Application $MUI_TEMP")
  
  # ----------------------------------------------------------------------------
  #  Add menu link for documentations
  # ----------------------------------------------------------------------------
  
  
  IF(EMGU_LITERT_DOCUMENTATION_BUILD)
    #SET(CPACK_NSIS_EXTRA_INSTALL_COMMANDS "${CPACK_NSIS_EXTRA_INSTALL_COMMANDS}\nCreateDirectory \\\"$SMPROGRAMS\\\\$STARTMENU_FOLDER\\\\Documentation\\\" ")
    
    LIST(APPEND CPACK_COMPONENTS_ALL emgulitert_document)
    set(CPACK_COMPONENT_EMGULITERT_DOCUMENT_DISPLAY_NAME "Emgu LiteRT Documentation")
    set(CPACK_COMPONENT_EMGULITERT_DOCUMENT_DEPENDS emgulitert_binary)
    #IF (HAVE_WINDESKTOP)
    #  SET(CPACK_NSIS_EXTRA_INSTALL_COMMANDS "${CPACK_NSIS_EXTRA_INSTALL_COMMANDS}\nCreateShortCut \\\"$SMPROGRAMS\\\\$STARTMENU_FOLDER\\\\Documentation\\\\Emgu TF Documentation.lnk\\\"  \\\"$INSTDIR\\\\Emgu.TF.Documentation.chm\\\" ")	
    #  SET(CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS "${CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS}\n Delete \\\"$SMPROGRAMS\\\\$MUI_TEMP\\\\Documentation\\\\Emgu TF Documentation.lnk\\\" ")
    #ENDIF()
    #IF (HAVE_WINDESKTOP_LITE)
    #  SET(CPACK_NSIS_EXTRA_INSTALL_COMMANDS "${CPACK_NSIS_EXTRA_INSTALL_COMMANDS}\nCreateShortCut \\\"$SMPROGRAMS\\\\$STARTMENU_FOLDER\\\\Documentation\\\\Emgu LiteRT Documentation.lnk\\\"  \\\"$INSTDIR\\\\Emgu.LiteRT.Documentation.chm\\\" ")	
    #  SET(CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS "${CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS}\n Delete \\\"$SMPROGRAMS\\\\$MUI_TEMP\\\\Documentation\\\\Emgu LiteRT Documentation.lnk\\\" ")
    #ENDIF()
    
    #SET(CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS "${CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS}\nRMDir  \\\"$SMPROGRAMS\\\\$MUI_TEMP\\\\Documentation\\\" ")
  ENDIF()
  
  # ----------------------------------------------------------------------------
  #  Add menu link for web sites
  # ----------------------------------------------------------------------------
  #LIST(APPEND CPACK_NSIS_MENU_LINKS "${EMGUTF_MAIN_WEB_URL}" "Emgu TF wiki")
  #LIST(APPEND CPACK_NSIS_MENU_LINKS "https://github.com/emgucv/emgutf/discussions" "Discussions")
  #LIST(APPEND CPACK_NSIS_MENU_LINKS "https://github.com/emgucv/emgu_litert/issues" "Issues Tracking")
  
  # ----------------------------------------------------------------------------
  #  Add menu link for Visual Studio solutions 
  # ----------------------------------------------------------------------------
  #SET(CPACK_NSIS_EXTRA_INSTALL_COMMANDS "${CPACK_NSIS_EXTRA_INSTALL_COMMANDS}\nCreateDirectory \\\"$SMPROGRAMS\\\\$STARTMENU_FOLDER\\\\Visual Studio Solution\\\" ")
  #IF (HAVE_WINDESKTOP)
  #  SET(CPACK_NSIS_EXTRA_INSTALL_COMMANDS "${CPACK_NSIS_EXTRA_INSTALL_COMMANDS}\nCreateShortCut \\\"$SMPROGRAMS\\\\$STARTMENU_FOLDER\\\\Visual Studio Solution\\\\Emgu TF Visual Studio Examples.lnk\\\"  \\\"$INSTDIR\\\\Solution\\\\Windows.Desktop\\\\Emgu.TF.Example.sln\\\" ")	
  #  SET(CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS "${CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS}\n Delete \\\"$SMPROGRAMS\\\\$MUI_TEMP\\\\Visual Studio Solution\\\\Emgu TF Visual Studio Examples.lnk\\\" ")
  #ENDIF()
  #IF (HAVE_WINDESKTOP_LITE)
  #  SET(CPACK_NSIS_EXTRA_INSTALL_COMMANDS "${CPACK_NSIS_EXTRA_INSTALL_COMMANDS}\nCreateShortCut \\\"$SMPROGRAMS\\\\$STARTMENU_FOLDER\\\\Visual Studio Solution\\\\Emgu TF Lite Visual Studio Examples.lnk\\\"  \\\"$INSTDIR\\\\Solution\\\\Windows.Desktop\\\\Emgu.LiteRT.Example.sln\\\" ")	
  #  SET(CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS "${CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS}\n Delete \\\"$SMPROGRAMS\\\\$MUI_TEMP\\\\Visual Studio Solution\\\\Emgu TF Lite Visual Studio Examples.lnk\\\" ")
  #ENDIF()
  
  #SET(CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS "${CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS}\nRMDir  \\\"$SMPROGRAMS\\\\$MUI_TEMP\\\\Visual Studio Solution\\\" ")
  
  # ----------------------------------------------------------------------------
  #  Add menu link for Licenses 
  # ----------------------------------------------------------------------------
  #SET(CPACK_NSIS_EXTRA_INSTALL_COMMANDS "${CPACK_NSIS_EXTRA_INSTALL_COMMANDS}\nCreateDirectory \\\"$SMPROGRAMS\\\\$STARTMENU_FOLDER\\\\License\\\" ")
  
  #SET(CPACK_NSIS_EXTRA_INSTALL_COMMANDS "${CPACK_NSIS_EXTRA_INSTALL_COMMANDS}\nCreateShortCut \\\"$SMPROGRAMS\\\\$STARTMENU_FOLDER\\\\License\\\\Emgu TF License.lnk\\\"  \\\"$INSTDIR\\\\${LICENSE_FILE_NAME}\\\" ")	
  #SET(CPACK_NSIS_EXTRA_INSTALL_COMMANDS "${CPACK_NSIS_EXTRA_INSTALL_COMMANDS}\nCreateShortCut \\\"$SMPROGRAMS\\\\$STARTMENU_FOLDER\\\\License\\\\Tensorflow License.lnk\\\"  \\\"$INSTDIR\\\\tensorflow\\\\LICENSE\\\" ")
  
  #SET(CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS "${CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS}\n Delete \\\"$SMPROGRAMS\\\\$MUI_TEMP\\\\License\\\\Emgu TF License.lnk\\\" ")
  #SET(CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS "${CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS}\n Delete \\\"$SMPROGRAMS\\\\$MUI_TEMP\\\\License\\\\Tensorflow License.lnk\\\" ")
  
  #SET(CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS "${CPACK_NSIS_EXTRA_UNINSTALL_COMMANDS}\nRMDir  \\\"$SMPROGRAMS\\\\$MUI_TEMP\\\\License\\\" ")
  
  #IF(EMGU_TF_EXAMPLE_BUILD AND NOT NETFX_CORE)
  #  LIST(APPEND CPACK_COMPONENTS_ALL emgulitert_example_binary)
  #  SET(CPACK_COMPONENT_EMGULITERT_EXAMPLE_BINARY_DISPLAY_NAME "Emgu TF Examples (Binary)")
  #  SET(CPACK_COMPONENT_EMGULITERT_EXAMPLE_BINARY_DEPENDS emgulitert_binary)
  #ENDIF()
  
  set(CPACK_COMPONENT_MAIN_DISPLAY_NAME "Tensorflow Native Binary")
  set(CPACK_COMPONENT_MAIN_REQUIRED ON)
  set(CPACK_COMPONENT_EMGULITERT_BINARY_DISPLAY_NAME "Emgu LiteRT (Binary)")
  set(CPACK_COMPONENT_EMGULITERT_BINARY_REQUIRED ON)
  #set(CPACK_COMPONENT_EMGULITERT_BINARY_DEPENDS libs)
  set(CPACK_COMPONENT_EMGULITERT_SOURCE_DISPLAY_NAME "Emgu LiteRT (Source)")
  set(CPACK_COMPONENT_EMGULITERT_SOURCE_DEPENDS emgulitert_binary)
  set(CPACK_COMPONENT_EMGULITERT_EXAMPLE_SOURCE_DISPLAY_NAME "Emgu LiteRT Examples (Source)")
  set(CPACK_COMPONENT_EMGULITERT_EXAMPLE_SOURCE_DEPENDS emgulitert_source)
  
  IF (${CMAKE_VERSION} VERSION_GREATER "3.19.0")
    IF(EMGU_SIGN_FOUND AND WIN32)
	  #SET(NSIS_PACKAGE_FILE ${CMAKE_BINARY_DIR}/lib${CPACK_PACKAGE_NAME}-${CPACK_PACKAGE_VERSION}.exe)
      #MESSAGE(STATUS "CPACK_PACKAGE_FILES: ${NSIS_PACKAGE_FILE}")
	  STRING(REGEX REPLACE "/" "\\\\\\\\" WIN_CMAKE_COMMAND "${CMAKE_COMMAND}" )
	  STRING(REGEX REPLACE "/" "\\\\\\\\" WIN_EMGU_SIGN_EXECUTABLE "${EMGU_SIGN_EXECUTABLE}")
	  STRING(REGEX REPLACE "/" "\\\\\\\\" WIN_PACKAGE_FILE "${CMAKE_BINARY_DIR}/lib${CPACK_PACKAGE_NAME}-${CPACK_PACKAGE_VERSION}.exe")
	  STRING(REGEX REPLACE "/" "\\\\\\\\" WIN_PACKAGE_FOLDER "${CMAKE_BINARY_DIR}/signed")
	  STRING(REGEX REPLACE "/" "\\\\\\\\" WIN_SIGNTOOL_EXECUTABLE "${SIGNTOOL_EXECUTABLE}")
	  #FILE(WRITE "${CMAKE_BINARY_DIR}/sign_package.txt" "add_custom_command(OUTPUT ${WIN_PACKAGE_FOLDER}/lib${CPACK_PACKAGE_NAME}-${CPACK_PACKAGE_VERSION}.exe\n")
	  FILE(WRITE "${CMAKE_BINARY_DIR}/sign_package.cmake" "EXECUTE_PROCESS(COMMAND \"${WIN_CMAKE_COMMAND}\" -E make_directory \"${CMAKE_BINARY_DIR}/signed\")\n")
	  FILE(APPEND "${CMAKE_BINARY_DIR}/sign_package.cmake" "EXECUTE_PROCESS(COMMAND \"${WIN_EMGU_SIGN_EXECUTABLE}\" \"${WIN_PACKAGE_FILE}\" \"${WIN_PACKAGE_FOLDER}\" \"${WIN_SIGNTOOL_EXECUTABLE}\"  )")
      LIST(APPEND CPACK_POST_BUILD_SCRIPTS "${CMAKE_BINARY_DIR}/sign_package.cmake")
	  #LIST(APPEND CPACK_POST_BUILD_SCRIPTS "${WIN_EMGU_SIGN_EXECUTABLE} ${CMAKE_BINARY_DIR}/lib${CPACK_PACKAGE_NAME}-${CPACK_PACKAGE_VERSION}.exe ${CMAKE_BINARY_DIR}/signed")
	ENDIF()
  ENDIF()
ELSEIF (APPLE)
ELSE() #LINUX
ENDIF()  

MESSAGE(STATUS "CPACK_GENERATOR: ${CPACK_GENERATOR}")
INCLUDE (CPack) 
