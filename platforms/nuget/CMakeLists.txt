# --------------------------------------------------------
#  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
# --------------------------------------------------------

IF (HAVE_WINDESKTOP_X64_LITE)
  ADD_SUBDIRECTORY(Emgu.runtime.windows.msvc.rt.x64)
ENDIF()

IF (HAVE_WINDESKTOP_X86_LITE)
  ADD_SUBDIRECTORY(Emgu.runtime.windows.msvc.rt.x86)
ENDIF()

IF (HAVE_WINDESKTOP_LITE)
  add_subdirectory(Emgu.LiteRT.runtime.windows)
  add_subdirectory(Emgu.TF.Lite.runtime.windows)
  add_subdirectory(Emgu.LiteRT.LM.runtime.windows)
ENDIF()


IF(HAVE_MACOS_LITERT)
  add_subdirectory(Emgu.LiteRT.runtime.macos)
  add_subdirectory(Emgu.TF.Lite.runtime.macos)
  add_subdirectory(Emgu.LiteRT.LM.runtime.macos)
  add_subdirectory(Emgu.LiteRT.Metal.runtime.macos)
  add_subdirectory(Emgu.LiteRT.WebGPU.runtime.macos)
ENDIF()

IF(HAVE_WINDOWS_LITERT_GPU)
  add_subdirectory(Emgu.LiteRT.WebGPU.runtime.windows)
ENDIF()

# NVIDIA TensorRT-RTX (the "npu" backend): NVIDIA's runtime from TENSORRT_RTX_ROOT, and LiteRT's NVIDIA plugins.
IF(HAVE_WINDOWS_CUDART_12)
  add_subdirectory(Emgu.runtime.windows.cuda.rt)
ENDIF()
IF(HAVE_WINDOWS_TENSORRT_RTX)
  add_subdirectory(Emgu.runtime.windows.tensorrt.rtx)
ENDIF()
IF(HAVE_WINDOWS_LITERT_NVIDIA)
  add_subdirectory(Emgu.LiteRT.NVIDIA.runtime.windows)
ENDIF()

#IF ( HAVE_ANDROID_LITE )
#  add_subdirectory(Emgu.LiteRT.runtime.xamarin.android)
#ENDIF()

#IF ( HAVE_IOS_LITE )
#  add_subdirectory(Emgu.LiteRT.runtime.xamarin.ios)
#ENDIF()

add_subdirectory(Emgu.LiteRT.runtime.ubuntu)
add_subdirectory(Emgu.LiteRT.LM.runtime.ubuntu)
add_subdirectory(Emgu.TF.Lite.runtime.ubuntu)

# NVIDIA TensorRT-RTX on Ubuntu x64 (after the Ubuntu packages, whose LiteRT-LM package the plugins' package depends on).
IF(HAVE_LINUX_CUDART_12)
  add_subdirectory(Emgu.runtime.linux.cuda.rt)
ENDIF()
IF(HAVE_LINUX_TENSORRT_RTX)
  add_subdirectory(Emgu.runtime.linux.tensorrt.rtx)
ENDIF()
IF(HAVE_UBUNTU_LITERT_NVIDIA)
  add_subdirectory(Emgu.LiteRT.NVIDIA.runtime.ubuntu)
ENDIF()

add_subdirectory(Emgu.LiteRT.runtime.debian-arm)
add_subdirectory(Emgu.LiteRT.runtime.debian-arm64)
add_subdirectory(Emgu.LiteRT.LM.runtime.debian-arm64)
add_subdirectory(Emgu.TF.Lite.runtime.debian-arm)
add_subdirectory(Emgu.TF.Lite.runtime.debian-arm64)

#add_subdirectory(Emgu.LiteRT.runtime.maui)

#add_subdirectory(Emgu.TF.runtime.maui)
