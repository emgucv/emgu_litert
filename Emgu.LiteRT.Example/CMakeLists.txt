# --------------------------------------------------------
#  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------


IF(HAVE_ANDROID_LITE OR HAVE_IOS_LITE OR HAVE_WINDESKTOP_LITE)
  INSTALL(
    DIRECTORY
    "${CMAKE_CURRENT_SOURCE_DIR}/Maui"
    DESTINATION Emgu.LiteRT.Example/Maui
    COMPONENT emgulitert_example_source
    FILES_MATCHING 
    PATTERN "*.cs"
    PATTERN "*.csproj"
    PATTERN "*.config"
    PATTERN "*.shproj"
    PATTERN "*.projitems"
    PATTERN "*.axml"
    PATTERN "*.xaml"
    PATTERN "*.xml"
    PATTERN "*.txt"
    PATTERN "*.png"
    PATTERN "*.dll"
    PATTERN "*.json"
    PATTERN ".git" EXCLUDE
    PATTERN "Debug" EXCLUDE
    PATTERN "Release" EXCLUDE  
    )
ENDIF()
  
# The MAUI demo's Android .apk, built with the other projects (as Emgu CV does for its MAUI demo) and copied to package/.
# One dotnet build takes one target framework, so the other platforms' demos are not built here: the MAUI projects of
# the platform's own build (README.md) do those. The native libraries (lib/android/<abi>/, built by
# platforms/android/bazel_build_litert) must be there first: HAVE_ANDROID_LITE. Needs the Android SDK; turn it off with
# -DEMGU_LITERT_BUILD_MAUI_DEMO_ANDROID=OFF.
OPTION(EMGU_LITERT_BUILD_MAUI_DEMO_ANDROID "Build the MAUI demo's Android .apk" ON)
IF(EMGU_LITERT_BUILD_MAUI_DEMO_ANDROID AND HAVE_ANDROID_LITE AND DOTNET_FOUND AND (WIN32 OR APPLE))
  PROJECT(Example.Maui.Demo.Android)
  BUILD_DOTNET_PROJ(${PROJECT_NAME} "${CMAKE_CURRENT_SOURCE_DIR}/Maui/Maui.Demo.Lite.csproj" "/p:TargetFrameworks=net${DOTNET_VERSION_MAJOR}.0-android" ALL)
  SET_TARGET_PROPERTIES(${PROJECT_NAME} PROPERTIES FOLDER "Emgu.LiteRT.Examples")
  # The native libraries and the packages the demo's runtime references come first.
  FOREACH(_dep Emgu.LiteRT.runtime.maui.android Emgu.LiteRT.LM.runtime.maui.android Emgu.LiteRT.OpenCL.runtime.maui.android
      Emgu.LiteRT.LM.Maui Emgu.LiteRT.LM.Maui.CV)
    IF(TARGET ${_dep})
      ADD_DEPENDENCIES(${PROJECT_NAME} ${_dep})
    ENDIF()
  ENDFOREACH()
  ADD_CUSTOM_COMMAND(
    TARGET ${PROJECT_NAME}
    POST_BUILD
    COMMAND ${CMAKE_COMMAND}
      -DSRC_DIR=${CMAKE_CURRENT_SOURCE_DIR}/Maui/bin/${DEFAULT_CS_CONFIG}/net${DOTNET_VERSION_MAJOR}.0-android
      -DDEST_DIR=${CMAKE_SOURCE_DIR}/package
      -P ${CMAKE_SOURCE_DIR}/cmake/CopyMauiApk.cmake
    COMMENT "Copying the MAUI Android demo .apk to ${CMAKE_SOURCE_DIR}/package")
ENDIF()


# The MAUI demo's signed Windows .msix (x64), as Emgu CV's MAUI demo builds its own: one dotnet publish with
# Platform and RuntimeIdentifier pinned (MAUI would take the build machine's architecture otherwise), signed with Emgu's
# code-signing certificate and named Emgu.LiteRT.Maui.Demo.windows.x64.<version>.msix (Maui/WindowsMsix.targets), then
# copied to package/. Only on a machine with Emgu's signing tool (EmguSign.bat, FindCodeSign.cmake): without the
# certificate the publish would fail, or give a package nobody could install. x64 only: the native libraries
# (lib/runtimes/win-x64/native) and the WebGPU bundle, which the package carries when it is there, are built for x64.
OPTION(EMGU_LITERT_BUILD_MAUI_DEMO_WINDOWS_MSIX "Build the MAUI demo's signed Windows x64 .msix" ON)
IF(EMGU_LITERT_BUILD_MAUI_DEMO_WINDOWS_MSIX AND WIN32 AND HAVE_WINDESKTOP_X64_LITE AND DOTNET_FOUND)
  IF(EMGU_SIGN_FOUND)
    PROJECT(Example.Maui.Demo.Windows.Msix)
    SET(MAUI_WINDOWS_MSIX_NAME "Emgu.LiteRT.Maui.Demo.windows.x64.${CPACK_PACKAGE_VERSION}")
    ADD_CUSTOM_TARGET(${PROJECT_NAME} ALL
      COMMAND "${DOTNET_EXECUTABLE}" publish "${CMAKE_CURRENT_SOURCE_DIR}/Maui/Maui.Demo.Lite.csproj"
        -c ${DEFAULT_CS_CONFIG} -f net${DOTNET_VERSION_MAJOR}.0-windows10.0.22621.0
        -p:Platform=x64 -p:RuntimeIdentifier=win-x64 -p:WindowsPackageType=MSIX -p:EmguLiteRTMsix=true
      COMMAND ${CMAKE_COMMAND}
        "-DSRC_DIR=${CMAKE_CURRENT_SOURCE_DIR}/Maui"
        "-DDEST_DIR=${CMAKE_SOURCE_DIR}/package"
        "-DPACKAGE_NAME=${MAUI_WINDOWS_MSIX_NAME}"
        -P "${CMAKE_SOURCE_DIR}/cmake/CopyMauiMsix.cmake"
      COMMENT "Building the MAUI demo's signed Windows .msix (x64) and copying it to ${CMAKE_SOURCE_DIR}/package")
    SET_TARGET_PROPERTIES(${PROJECT_NAME} PROPERTIES FOLDER "Emgu.LiteRT.Examples")
    # The packages the demo references from platforms/nuget come first (the WebGPU bundle's among them).
    FOREACH(_dep Emgu.LiteRT.WebGPU.runtime.windows.nuget Emgu.LiteRT.runtime.windows.nuget Emgu.LiteRT.LM.runtime.windows.nuget
        Emgu.TF.Lite.runtime.windows.nuget Emgu.LiteRT.LM.Maui Emgu.LiteRT.LM.Maui.CV)
      IF(TARGET ${_dep})
        ADD_DEPENDENCIES(${PROJECT_NAME} ${_dep})
      ENDIF()
    ENDFOREACH()
  ELSE()
    MESSAGE(STATUS "EmguSign.bat not found - skipping the MAUI demo's signed Windows .msix")
  ENDIF()
ENDIF()

# The MAUI demo's Mac Catalyst app (arm64) for download outside the Mac App Store, as Emgu CV's MAUI demo makes its own:
# Maui/tools/package_catalyst builds it, signs it with the keychain's "Developer ID Application" identity, has Apple
# notarize it and puts Emgu.LiteRT.Maui.Demo.maccatalyst.arm64.<version>.zip in package/. Without that identity it only
# warns. Each build uploads the app to Apple and waits for the answer; turn it off with
# -DEMGU_LITERT_BUILD_MAUI_DEMO_MACCATALYST=OFF.
OPTION(EMGU_LITERT_BUILD_MAUI_DEMO_MACCATALYST "Build the MAUI demo's signed, notarized Mac Catalyst .zip" ON)
IF(EMGU_LITERT_BUILD_MAUI_DEMO_MACCATALYST AND APPLE AND HAVE_MAUI_MAC_LITE AND DOTNET_FOUND)
  PROJECT(Example.Maui.Demo.MacCatalyst)
  ADD_CUSTOM_TARGET(${PROJECT_NAME} ALL
    COMMAND ${CMAKE_COMMAND} -E env "DOTNET=${DOTNET_EXECUTABLE}"
      "${CMAKE_CURRENT_SOURCE_DIR}/Maui/tools/package_catalyst" "${CPACK_PACKAGE_VERSION}" "${CMAKE_SOURCE_DIR}/package"
    COMMENT "Building the MAUI demo's signed, notarized Mac Catalyst .zip in ${CMAKE_SOURCE_DIR}/package")
  SET_TARGET_PROPERTIES(${PROJECT_NAME} PROPERTIES FOLDER "Emgu.LiteRT.Examples")
  # The packages the demo's runtime references come first; the Android demo too, because both builds restore the same project.
  FOREACH(_dep Emgu.LiteRT.runtime.maui.macos Emgu.LiteRT.LM.runtime.maui.macos Emgu.LiteRT.Metal.runtime.maui.macos
      Emgu.LiteRT.LM.Maui Emgu.LiteRT.LM.Maui.CV Example.Maui.Demo.Android)
    IF(TARGET ${_dep})
      ADD_DEPENDENCIES(${PROJECT_NAME} ${_dep})
    ENDIF()
  ENDFOREACH()
ENDIF()

add_subdirectory(Inception.Console.Lite)

add_subdirectory(CodingAgent)

add_subdirectory(CVInterop.Lite)

