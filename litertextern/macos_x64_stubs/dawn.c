/*
 * macOS x86_64 stand-in for Google's prebuilt Dawn (libwebgpu_dawn.dylib), which LiteRT-LM ships for arm64 only
 * (LiteRT-LM/prebuilt/macos_arm64). liblitert-lm.dylib's WebGPU top-k sampler imports these wgpu* functions, so the
 * x86_64 library doesn't load without them. Every function returns 0/NULL: the sampler can't run, and on an Intel Mac the
 * model runs on the CPU anyway (LiteRT's Metal accelerator is also arm64 only).
 * The list is the wgpu* symbols the x86_64 liblitert-lm.dylib leaves undefined (nm -u); regenerate it when LiteRT-LM
 * changes, with the build failing at load time as "symbol not found in flat namespace '_wgpu...'".
 * Built into a dylib by platforms/macos/bazel_build_macos for the x86_64 pass only.
 */
long long wgpuAdapterGetInstance(void) { return 0; }
long long wgpuAdapterInfoFreeMembers(void) { return 0; }
long long wgpuAdapterRelease(void) { return 0; }
long long wgpuBindGroupAddRef(void) { return 0; }
long long wgpuBindGroupLayoutAddRef(void) { return 0; }
long long wgpuBindGroupLayoutRelease(void) { return 0; }
long long wgpuBindGroupRelease(void) { return 0; }
long long wgpuBufferAddRef(void) { return 0; }
long long wgpuBufferDestroy(void) { return 0; }
long long wgpuBufferGetConstMappedRange(void) { return 0; }
long long wgpuBufferGetMappedRange(void) { return 0; }
long long wgpuBufferGetSize(void) { return 0; }
long long wgpuBufferGetUsage(void) { return 0; }
long long wgpuBufferMapAsync(void) { return 0; }
long long wgpuBufferRelease(void) { return 0; }
long long wgpuBufferUnmap(void) { return 0; }
long long wgpuCommandBufferAddRef(void) { return 0; }
long long wgpuCommandBufferRelease(void) { return 0; }
long long wgpuCommandEncoderBeginComputePass(void) { return 0; }
long long wgpuCommandEncoderCopyBufferToBuffer(void) { return 0; }
long long wgpuCommandEncoderFinish(void) { return 0; }
long long wgpuCommandEncoderRelease(void) { return 0; }
long long wgpuCommandEncoderResolveQuerySet(void) { return 0; }
long long wgpuComputePassEncoderAddRef(void) { return 0; }
long long wgpuComputePassEncoderDispatchWorkgroups(void) { return 0; }
long long wgpuComputePassEncoderEnd(void) { return 0; }
long long wgpuComputePassEncoderRelease(void) { return 0; }
long long wgpuComputePassEncoderSetBindGroup(void) { return 0; }
long long wgpuComputePassEncoderSetPipeline(void) { return 0; }
long long wgpuComputePipelineAddRef(void) { return 0; }
long long wgpuComputePipelineRelease(void) { return 0; }
long long wgpuCreateInstance(void) { return 0; }
long long wgpuDeviceAddRef(void) { return 0; }
long long wgpuDeviceCreateBindGroup(void) { return 0; }
long long wgpuDeviceCreateBindGroupLayout(void) { return 0; }
long long wgpuDeviceCreateBuffer(void) { return 0; }
long long wgpuDeviceCreateCommandEncoder(void) { return 0; }
long long wgpuDeviceCreateComputePipeline(void) { return 0; }
long long wgpuDeviceCreatePipelineLayout(void) { return 0; }
long long wgpuDeviceCreateQuerySet(void) { return 0; }
long long wgpuDeviceCreateShaderModule(void) { return 0; }
long long wgpuDeviceCreateTexture(void) { return 0; }
long long wgpuDeviceGetAdapter(void) { return 0; }
long long wgpuDeviceGetAdapterInfo(void) { return 0; }
long long wgpuDeviceGetLimits(void) { return 0; }
long long wgpuDeviceGetQueue(void) { return 0; }
long long wgpuDeviceHasFeature(void) { return 0; }
long long wgpuDeviceRelease(void) { return 0; }
long long wgpuInstanceAddRef(void) { return 0; }
long long wgpuInstanceRelease(void) { return 0; }
long long wgpuInstanceWaitAny(void) { return 0; }
long long wgpuPipelineLayoutAddRef(void) { return 0; }
long long wgpuPipelineLayoutRelease(void) { return 0; }
long long wgpuQuerySetAddRef(void) { return 0; }
long long wgpuQuerySetRelease(void) { return 0; }
long long wgpuQueueOnSubmittedWorkDone(void) { return 0; }
long long wgpuQueueRelease(void) { return 0; }
long long wgpuQueueSubmit(void) { return 0; }
long long wgpuQueueWriteBuffer(void) { return 0; }
long long wgpuQueueWriteTexture(void) { return 0; }
long long wgpuSamplerAddRef(void) { return 0; }
long long wgpuSamplerRelease(void) { return 0; }
long long wgpuShaderModuleRelease(void) { return 0; }
long long wgpuTextureAddRef(void) { return 0; }
long long wgpuTextureCreateView(void) { return 0; }
long long wgpuTextureDestroy(void) { return 0; }
long long wgpuTextureRelease(void) { return 0; }
long long wgpuTextureViewAddRef(void) { return 0; }
long long wgpuTextureViewRelease(void) { return 0; }
