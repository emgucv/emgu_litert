#!/bin/bash -v

sudo apt install build-essential clang protobuf-compiler libprotobuf-dev \
  python-is-python3

if [ "$1" == "cuda" ]; then
  # WSL2 (the kernel's name says so): the GPU driver is Windows', reached through /usr/lib/wsl/lib (libcuda.so.1). Ubuntu's
  # CUDA packages below pull in a native Linux driver library (libnvidia-compute-*), whose libcuda.so.1 finds no GPU under WSL2
  # ("no CUDA-capable device") and, in /usr/lib/x86_64-linux-gnu, can be found before WSL's. So under WSL2 install NVIDIA's
  # CUDA 12.9 toolkit from its WSL-Ubuntu repository instead, which has no driver packages (it installs /usr/local/cuda-12.9,
  # which the TensorRT-RTX build in bazel_build_litert looks for), and GCC 14 for nvcc (CUDA 12.9 accepts GCC up to 14; Ubuntu
  # 26.04's default is 15). No cuDNN: the TensorRT-RTX plugins don't use it, and the WSL-Ubuntu repository has none.
  # See platforms/ubuntu/README.ubuntu-tensorrt.md.
  if grep -qi microsoft /proc/sys/kernel/osrelease 2>/dev/null; then
    if [ "$(uname -m)" != "x86_64" ]; then
      echo "NVIDIA's CUDA repository for WSL-Ubuntu is x86_64 only"
      exit 1
    fi
    if dpkg -l 'libnvidia-compute-*' 2>/dev/null | grep -q '^ii'; then
      echo "Warning: a native Linux NVIDIA driver library is installed ($(dpkg -l 'libnvidia-compute-*' | awk '/^ii/{print $2}' | tr '\n' ' ')); under WSL2 its libcuda.so.1 finds no GPU. Remove it, and Ubuntu's CUDA packages that depend on it, unless something else needs them (platforms/ubuntu/README.ubuntu-tensorrt.md)."
    fi
    if ! dpkg -s cuda-keyring >/dev/null 2>&1; then
      KEYRING_DIR=$(mktemp -d)
      wget -O $KEYRING_DIR/cuda-keyring_1.1-1_all.deb https://developer.download.nvidia.com/compute/cuda/repos/wsl-ubuntu/x86_64/cuda-keyring_1.1-1_all.deb || exit 1
      sudo dpkg -i $KEYRING_DIR/cuda-keyring_1.1-1_all.deb || exit 1
      rm -rf $KEYRING_DIR
    fi
    sudo apt-get update
    sudo apt-get install cuda-toolkit-12-9 g++-14
  else
    sudo apt-get install nvidia-cuda-dev nvidia-cuda-toolkit nvidia-cudnn libcudnn-frontend-dev nvidia-cuda-toolkit-gcc
  fi
fi
