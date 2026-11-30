# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------
# Copies the signed .msix of the MAUI demo's Windows build into DEST_DIR (created if it doesn't exist yet), as
# CopyMauiApk.cmake does the Android .apk. The packaging writes it to
# <SRC_DIR>/AppPackages/<name>_Test/<name>.msix (WindowsMsix.targets names it Emgu.LiteRT.Maui.Demo.windows.<platform>.<version>),
# a folder named after the version, hence a cmake -P script with FILE(GLOB) rather than a copy command (cmd's copy
# doesn't expand wildcards in a folder name).
#
# Expects -DSRC_DIR=<the demo's folder> -DDEST_DIR=<repo>/package -DPACKAGE_NAME=<name without .msix>

FILE(GLOB EMGU_MAUI_MSIX_FILES "${SRC_DIR}/AppPackages/*/${PACKAGE_NAME}.msix")
IF(NOT EMGU_MAUI_MSIX_FILES)
  MESSAGE(FATAL_ERROR "No ${PACKAGE_NAME}.msix found under ${SRC_DIR}/AppPackages - did the publish step run?")
ENDIF()
FILE(MAKE_DIRECTORY "${DEST_DIR}")
FILE(COPY ${EMGU_MAUI_MSIX_FILES} DESTINATION "${DEST_DIR}")
MESSAGE(STATUS "Copied ${EMGU_MAUI_MSIX_FILES} to ${DEST_DIR}")
