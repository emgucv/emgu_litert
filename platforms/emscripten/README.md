# WebAssembly

`cmake_build_litert` (macOS, Linux) compiles `tfliteextern`, with TensorFlow Lite in it, to `lib/runtimes/browser-wasm/native/tfliteextern.a`
and packs it as `platforms/nuget/Emgu.TF.Lite.runtime.webassembly.<version>.nupkg` for Blazor WebAssembly apps.

```bash
dotnet workload install wasm-tools      # once; .NET 11
platforms/emscripten/cmake_build_litert
```

The sample, `Emgu.LiteRT.Example/HelloWorld.Blazor` (live at https://emgucv.github.io/emgu_litert/), uses the package from `platforms/nuget`:

```bash
dotnet run --project Emgu.LiteRT.Example/HelloWorld.Blazor/HelloWorld.Blazor.csproj
```

After building the package again without a new commit its version is the same, and NuGet keeps using the copy it has: delete
`~/.nuget/packages/emgu.tf.lite.runtime.webassembly` first.

How it works, and its limits: `docs/native-builds.md`, "WebAssembly".
