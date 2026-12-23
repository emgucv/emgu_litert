#include "tfliteextern.h"

#include <cstdarg>
#include <cstdint>
#include <cstdio>
#include <fstream>
#include <map>
#include <mutex>
#include <string>

#include "tflite/schema/schema_generated.h"

#ifdef __EMSCRIPTEN__
#include "tflite/minimal_logging.h"

// TFLite logs to stderr, which a Blazor WebAssembly app shows as "An unhandled error has occurred": leave its INFO lines out
// ("Created TensorFlow Lite XNNPACK delegate for CPU.").
[[maybe_unused]] static const tflite::LogSeverity tfePreviousLogSeverity =
    tflite::logging_internal::MinimalLogger::SetMinimumLogSeverity(tflite::TFLITE_LOG_WARNING);
#endif

// The thread count to give TFLite. WebAssembly built without -pthread has no threads: std::thread throws, and TFLite's default
// (-1) starts a pool of 4.
static int tfeEffectiveNumThreads(int numThreads) {
#if defined(__EMSCRIPTEN__) && !defined(__EMSCRIPTEN_PTHREADS__)
  (void)numThreads;
  return 1;
#else
  return numThreads;
#endif
}

// ---------------------------------------------------------------------------
// Error reporting
// ---------------------------------------------------------------------------

static TfeErrorCallback customErrorCallback = 0;

// The calling thread's errors since the last tfeClearPendingError, recorded whether or not a callback is set, as
// Emgu CV records OpenCV's: the managed side reads them after the call returns. A callback must only record too: a
// managed exception thrown from it would have to unwind through TFLite's frames, which .NET can't do (it ends the
// process on macOS and Linux).
static thread_local std::string pendingError;
static thread_local bool hasPendingError = false;

static void tfeReportError(void* /*userData*/, const char* format, va_list args) {
  char errBuffer[2048];
  errBuffer[0] = 0;
  int result = vsnprintf(errBuffer, sizeof(errBuffer), format, args);
  // vsnprintf returns the length the message would have had: a long message is cut to the buffer, an encoding error is -1.
  if (result < 0) {
    errBuffer[0] = 0;
    result = 0;
  } else if (result >= static_cast<int>(sizeof(errBuffer))) {
    result = static_cast<int>(sizeof(errBuffer)) - 1;
  }
  // TFLite often reports one failure as several messages (the node, then the call): keep them all, within reason.
  if (pendingError.size() < 16384) {
    if (hasPendingError) pendingError += '\n';
    pendingError += errBuffer;
  }
  hasPendingError = true;
  if (customErrorCallback) customErrorCallback(result, errBuffer);
}

const char* tfeGetPendingError() { return hasPendingError ? pendingError.c_str() : nullptr; }

void tfeClearPendingError() {
  pendingError.clear();
  hasPendingError = false;
}

static void tfeReportErrorf(const char* format, ...) {
  va_list args;
  va_start(args, format);
  tfeReportError(nullptr, format, args);
  va_end(args);
}

void tfeRedirectError(TfeErrorCallback errCallback) {
  customErrorCallback = errCallback;
}

// ---------------------------------------------------------------------------
// Model
// ---------------------------------------------------------------------------

static const tflite::SubGraph* tfePrimarySubgraph(const TfeModel* model) {
  if (!model || !model->buffer) return nullptr;
  const tflite::Model* m = tflite::GetModel(model->buffer);
  if (!m || !m->subgraphs() || m->subgraphs()->size() == 0) return nullptr;
  return m->subgraphs()->Get(0);
}

static TfeModel* tfeModelCreate(TfeModel* model) {
  model->model = TfLiteModelCreateWithErrorReporter(
      model->buffer, model->bufferSize, tfeReportError, nullptr);
  if (!model->model) {
    delete model;
    return nullptr;
  }
  return model;
}

TfeModel* tfeFlatBufferModelBuildFromFile(char* filename) {
  if (filename == nullptr) {
    tfeReportErrorf("No model file name was given.");
    return nullptr;
  }
  std::ifstream file(filename, std::ios::binary | std::ios::ate);
  if (!file) {
    tfeReportErrorf("Could not open '%s'.", filename);
    return nullptr;
  }
  // tellg() is -1 for something that isn't a file (a directory) or that can't be read: not a size to allocate.
  std::streamsize size = file.tellg();
  // 64-bit whatever the platform: std::streamsize is 32-bit on 32-bit Android and WebAssembly, where 4 GB wraps to 0.
  const long long maxModelSize = 4LL * 1024 * 1024 * 1024;
  if (size < 0 || size > maxModelSize) {
    tfeReportErrorf("'%s' is not a model file of a size that can be loaded.", filename);
    return nullptr;
  }
  file.seekg(0, std::ios::beg);

  // The Bazel builds have exceptions off (-fno-exceptions: no try/catch here), so the size above is the guard: a size that
  // can't be allocated would otherwise end the process, and a managed caller can't unwind a C++ exception either way.
  TfeModel* model = new TfeModel();
  model->ownedBuffer.resize(static_cast<size_t>(size));
  if (size > 0 && !file.read(model->ownedBuffer.data(), size)) {
    tfeReportErrorf("Could not read '%s'.", filename);
    delete model;
    return nullptr;
  }
  model->buffer = model->ownedBuffer.data();
  model->bufferSize = model->ownedBuffer.size();
  return tfeModelCreate(model);
}

TfeModel* tfeFlatBufferModelBuildFromBuffer(char* buffer, int bufferSize) {
  // The caller (FlatBufferModel in C#) keeps the buffer pinned for the lifetime of the model.
  TfeModel* model = new TfeModel();
  model->buffer = buffer;
  model->bufferSize = static_cast<size_t>(bufferSize);
  return tfeModelCreate(model);
}

bool tfeFlatBufferModelInitialized(TfeModel* model) {
  return model && model->model;
}

bool tfeFlatBufferModelCheckModelIdentifier(TfeModel* model) {
  if (!model || !model->buffer || model->bufferSize < 8 ||
      !tflite::ModelBufferHasIdentifier(model->buffer)) {
    tfeReportErrorf("Model provided has model identifier '%.4s', should be '%s'",
                    model && model->buffer && model->bufferSize >= 8 ? model->buffer + 4 : "",
                    tflite::ModelIdentifier());
    return false;
  }
  return true;
}

void tfeFlatBufferModelRelease(TfeModel** model) {
  if (*model) {
    TfLiteModelDelete((*model)->model);
    delete *model;
  }
  *model = 0;
}

// ---------------------------------------------------------------------------
// Op resolver
// ---------------------------------------------------------------------------

TfeOpResolver* tfeBuiltinOpResolverCreate(TfeOpResolver** opResolver) {
  TfeOpResolver* resolver = new TfeOpResolver();
  *opResolver = resolver;
  return resolver;
}

void tfeBuiltinOpResolverRelease(TfeOpResolver** resolver) {
  delete *resolver;
  *resolver = 0;
}

// ---------------------------------------------------------------------------
// Interpreter
// ---------------------------------------------------------------------------

// (Re)creates the C API interpreter from the model, thread count and delegates. Returns false on failure.
static bool tfeInterpreterRecreate(TfeInterpreter* interpreter) {
  if (interpreter->interpreter) {
    TfLiteInterpreterDelete(interpreter->interpreter);
    interpreter->interpreter = nullptr;
  }
  if (!interpreter->model || !interpreter->model->model) return false;

  TfLiteInterpreterOptions* options = TfLiteInterpreterOptionsCreate();
  TfLiteInterpreterOptionsSetNumThreads(options, tfeEffectiveNumThreads(interpreter->numThreads));
  TfLiteInterpreterOptionsSetErrorReporter(options, tfeReportError, nullptr);
  interpreter->interpreter =
      TfLiteInterpreterCreate(interpreter->model->model, options);
  TfLiteInterpreterOptionsDelete(options);
  if (!interpreter->interpreter) return false;

  for (TfLiteDelegate* delegate : interpreter->delegates) {
    if (TfLiteInterpreterModifyGraphWithDelegate(interpreter->interpreter, delegate) != kTfLiteOk)
      return false;
  }
  return true;
}

TfeInterpreter* tfeInterpreterCreate() {
  TfeInterpreter* interpreter = new TfeInterpreter();
  interpreter->model = nullptr;
  interpreter->interpreter = nullptr;
  interpreter->numThreads = -1;
  interpreter->tensorsAllocated = false;
  return interpreter;
}

static int tfeInterpreterBuildFromModel(TfeInterpreter* interpreter, TfeModel* model) {
  interpreter->model = model;
  interpreter->delegates.clear();
  interpreter->tensorsAllocated = false;
  return tfeInterpreterRecreate(interpreter) ? kTfLiteOk : kTfLiteError;
}

void tfeInterpreterCreateFromModel(
    TfeInterpreter** interpreter,
    TfeModel* model,
    TfeOpResolver* /*opResolver*/) {
  if (tfeInterpreterBuildFromModel(*interpreter, model) != kTfLiteOk) {
    // Match InterpreterBuilder: the interpreter is reset to null when it can't be built.
    tfeInterpreterRelease(interpreter);
  }
}

int tfeInterpreterAllocateTensors(TfeInterpreter* interpreter) {
  TfLiteStatus status = TfLiteInterpreterAllocateTensors(interpreter->interpreter);
  if (status == kTfLiteOk) interpreter->tensorsAllocated = true;
  return status;
}

int tfeInterpreterInvoke(TfeInterpreter* interpreter) {
  return TfLiteInterpreterInvoke(interpreter->interpreter);
}

TfLiteTensor* tfeInterpreterGetTensor(TfeInterpreter* interpreter, int index) {
  return TfLiteInterpreterGetTensor(interpreter->interpreter, index);
}

// The C API has no tensor or node count, so these come from the model's primary subgraph. Tensors or nodes
// added later by delegates are not included.
int tfeInterpreterTensorSize(TfeInterpreter* interpreter) {
  const tflite::SubGraph* subgraph = tfePrimarySubgraph(interpreter->model);
  return subgraph && subgraph->tensors() ? subgraph->tensors()->size() : 0;
}

int tfeInterpreterNodesSize(TfeInterpreter* interpreter) {
  const tflite::SubGraph* subgraph = tfePrimarySubgraph(interpreter->model);
  return subgraph && subgraph->operators() ? subgraph->operators()->size() : 0;
}

int tfeInterpreterGetInputSize(TfeInterpreter* interpreter) {
  return TfLiteInterpreterGetInputTensorCount(interpreter->interpreter);
}

void tfeInterpreterGetInput(TfeInterpreter* interpreter, int* input) {
  int count = TfLiteInterpreterGetInputTensorCount(interpreter->interpreter);
  memcpy(input, TfLiteInterpreterInputTensorIndices(interpreter->interpreter),
         count * sizeof(int));
}

const char* tfeInterpreterGetInputName(TfeInterpreter* interpreter, int index) {
  return TfLiteTensorName(
      TfLiteInterpreterGetInputTensor(interpreter->interpreter, index));
}

int tfeInterpreterResizeInputTensor(
    TfeInterpreter* interpreter,
    int input_index,
    int* input_dims,
    int input_dims_size) {
  return TfLiteInterpreterResizeInputTensor(
      interpreter->interpreter, input_index, input_dims, input_dims_size);
}

int tfeInterpreterGetOutputSize(TfeInterpreter* interpreter) {
  return TfLiteInterpreterGetOutputTensorCount(interpreter->interpreter);
}

int tfeInterpreterGetOutput(TfeInterpreter* interpreter, int* output) {
  int count = TfLiteInterpreterGetOutputTensorCount(interpreter->interpreter);
  memcpy(output, TfLiteInterpreterOutputTensorIndices(interpreter->interpreter),
         count * sizeof(int));
  return count;
}

const char* tfeInterpreterGetOutputName(TfeInterpreter* interpreter, int index) {
  return TfLiteTensorName(
      TfLiteInterpreterGetOutputTensor(interpreter->interpreter, index));
}

void tfeInterpreterSetNumThreads(TfeInterpreter* interpreter, int numThreads) {
  if (interpreter->numThreads == numThreads) return;
  // These are warnings on stderr rather than tfeReportError: the C# error handler throws from the callback,
  // which .NET can't unwind through native frames on macOS/Linux, and the C++ API this replaces accepted the
  // call silently.
  if (interpreter->tensorsAllocated) {
    // The C API can't change the thread count of a live interpreter, and re-creating it would invalidate the
    // tensors the caller already holds.
    fprintf(stderr, "tfliteextern: SetNumThreads(%d) ignored, it must be called before AllocateTensors.\n",
            numThreads);
    return;
  }
  interpreter->numThreads = numThreads;
  if (interpreter->model && !tfeInterpreterRecreate(interpreter))
    fprintf(stderr, "tfliteextern: failed to re-create the interpreter with %d threads.\n", numThreads);
}

void tfeInterpreterRelease(TfeInterpreter** interpreter) {
  if (*interpreter) {
    TfLiteInterpreterDelete((*interpreter)->interpreter);
    delete *interpreter;
  }
  *interpreter = 0;
}

int tfeInterpreterModifyGraphWithDelegate(
    TfeInterpreter* interpreter,
    TfLiteDelegate* delegate) {
  TfLiteStatus status =
      TfLiteInterpreterModifyGraphWithDelegate(interpreter->interpreter, delegate);
  // Remembered so a later re-create (SetNumThreads) can re-apply it.
  if (status == kTfLiteOk) interpreter->delegates.push_back(delegate);
  return status;
}

// ---------------------------------------------------------------------------
// Interpreter builder
// ---------------------------------------------------------------------------

TfeInterpreterBuilder* tfeInterpreterBuilderCreate(
    TfeModel* model,
    TfeOpResolver* /*opResolver*/) {
  TfeInterpreterBuilder* builder = new TfeInterpreterBuilder();
  builder->model = model;
  return builder;
}

void tfeInterpreterBuilderRelease(TfeInterpreterBuilder** builder) {
  delete *builder;
  *builder = 0;
}

int tfeInterpreterBuilderBuild(
    TfeInterpreterBuilder* builder,
    TfeInterpreter* interpreter) {
  return tfeInterpreterBuildFromModel(interpreter, builder->model);
}

// ---------------------------------------------------------------------------
// Tensor (TfLiteTensor is the public struct from common.h)
// ---------------------------------------------------------------------------

int tfeTensorGetType(TfLiteTensor* tensor) { return tensor->type; }

char* tfeTensorGetData(TfLiteTensor* tensor) { return tensor->data.raw; }

void tfeTensorGetQuantizationParams(
    TfLiteTensor* tensor,
    TfLiteQuantizationParams* params) {
  memcpy(params, &(tensor->params), sizeof(TfLiteQuantizationParams));
}

int tfeTensorGetAllocationType(TfLiteTensor* tensor) {
  return tensor->allocation_type;
}
int tfeTensorGetByteSize(TfLiteTensor* tensor) { return (int)tensor->bytes; }
const char* tfeTensorGetName(TfLiteTensor* tensor) { return tensor->name; }
TfLiteIntArray* tfeTensorGetDims(TfLiteTensor* tensor) { return tensor->dims; }
bool tfeTensorIsVariable(TfLiteTensor* tensor) { return tensor->is_variable; }

void tfeMemcpy(void* dst, void* src, int length) {
  // A negative length would become a huge size_t.
  if (length > 0 && dst != nullptr && src != nullptr) memcpy(dst, src, static_cast<size_t>(length));
}

// ---------------------------------------------------------------------------
// String tensor buffer
// ---------------------------------------------------------------------------

TfeDynamicBuffer* tfeDynamicBufferCreate() {
  TfeDynamicBuffer* buffer = new TfeDynamicBuffer();
  buffer->offset.push_back(0);
  return buffer;
}

void tfeDynamicBufferRelease(TfeDynamicBuffer** buffer) {
  delete *buffer;
  *buffer = 0;
}

void tfeDynamicBufferAddString(TfeDynamicBuffer* buffer, char* str, int len) {
  // The string tensor format stores int32 offsets: the strings and the table must stay under 2 GiB.
  if (len < 0 || (len > 0 && str == nullptr) ||
      static_cast<int64_t>(buffer->data.size()) + len > INT32_MAX - 64 * 1024 * 1024) {
    tfeReportErrorf("A string of %d bytes can't be added to the string tensor.", len);
    return;
  }
  if (len > 0) buffer->data.insert(buffer->data.end(), str, str + len);
  buffer->offset.push_back(buffer->offset.back() + len);
}

void tfeDynamicBufferWriteToTensor(
    TfeDynamicBuffer* buffer,
    TfLiteTensor* tensor,
    TfLiteIntArray* newShape) {
  const int64_t total = static_cast<int64_t>(sizeof(int32_t)) * (static_cast<int64_t>(buffer->offset.size()) + 1) +
                        static_cast<int64_t>(buffer->data.size());
  if (total > INT32_MAX) {
    tfeReportErrorf("The strings are too long for a string tensor.");
    return;
  }
  int32_t numStrings = static_cast<int32_t>(buffer->offset.size()) - 1;
  int32_t start = sizeof(int32_t) * (numStrings + 2);
  int32_t bytes = start + static_cast<int32_t>(buffer->data.size());

  // TfLiteTensorReset takes ownership of a malloc'd buffer (the tensor frees it with free()).
  char* tensorBuffer = static_cast<char*>(malloc(bytes));
  if (!tensorBuffer) return;
  memcpy(tensorBuffer, &numStrings, sizeof(int32_t));
  for (size_t i = 0; i < buffer->offset.size(); i++) {
    int32_t offset = start + buffer->offset[i];
    memcpy(tensorBuffer + sizeof(int32_t) * (i + 1), &offset, sizeof(int32_t));
  }
  if (!buffer->data.empty())
    memcpy(tensorBuffer + start, buffer->data.data(), buffer->data.size());

  if (newShape == nullptr) newShape = TfLiteIntArrayCopy(tensor->dims);
  TfLiteTensorReset(tensor->type, tensor->name, newShape, tensor->params,
                    tensorBuffer, bytes, kTfLiteDynamic, tensor->allocation,
                    tensor->is_variable, tensor);
}

// ---------------------------------------------------------------------------
// Int array
// ---------------------------------------------------------------------------

TfLiteIntArray* tfeIntArrayCreate(int size) {
  return TfLiteIntArrayCreate(size);
}
int tfeIntArrayGetSize(TfLiteIntArray* v) { return v->size; }
int* tfeIntArrayGetData(TfLiteIntArray* v) { return v->data; }
void tfeIntArrayRelease(TfLiteIntArray** v) {
  TfLiteIntArrayFree(*v);
  *v = 0;
}

// ---------------------------------------------------------------------------
// Delegates
// ---------------------------------------------------------------------------

// tfeTfLiteDelegateRelease is shared by every delegate type on the C# side, so remember how each delegate
// created here has to be deleted.
typedef void (*TfeDelegateDeleter)(TfLiteDelegate*);
static std::mutex delegateDeletersMutex;
static std::map<TfLiteDelegate*, TfeDelegateDeleter>& tfeDelegateDeleters() {
  static std::map<TfLiteDelegate*, TfeDelegateDeleter> deleters;
  return deleters;
}

static TfLiteDelegate* tfeTrackDelegate(TfLiteDelegate* delegate, TfeDelegateDeleter deleter) {
  if (delegate) {
    std::lock_guard<std::mutex> lock(delegateDeletersMutex);
    tfeDelegateDeleters()[delegate] = deleter;
  }
  return delegate;
}

void tfeTfLiteDelegateRelease(TfLiteDelegate** delegate) {
  if (*delegate) {
    TfeDelegateDeleter deleter = nullptr;
    {
      std::lock_guard<std::mutex> lock(delegateDeletersMutex);
      auto it = tfeDelegateDeleters().find(*delegate);
      if (it != tfeDelegateDeleters().end()) {
        deleter = it->second;
        tfeDelegateDeleters().erase(it);
      }
    }
    if (deleter) deleter(*delegate);
  }
  *delegate = 0;
}

// The C# StatefulNnApiDelegate keeps two pointers: this handle (for release) and the TfLiteDelegate* passed
// to ModifyGraphWithDelegate. With the NNAPI C API the handle just owns the delegate.
struct TfeStatefulNnApiDelegate {
  TfLiteDelegate* delegate;
};

TfeStatefulNnApiDelegate* tfeStatefulNnApiDelegateCreate(
    TfLiteDelegate** tfLiteDelegate) {
#ifdef __ANDROID__
  TfLiteNnapiDelegateOptions options = TfLiteNnapiDelegateOptionsDefault();
  TfLiteDelegate* delegate = TfLiteNnapiDelegateCreate(&options);
  *tfLiteDelegate = delegate;
  if (!delegate) return 0;
  TfeStatefulNnApiDelegate* d = new TfeStatefulNnApiDelegate();
  d->delegate = delegate;
  return d;
#else
  *tfLiteDelegate = 0;
  return 0;
#endif
}

void tfeStatefulNnApiDelegateRelease(TfeStatefulNnApiDelegate** delegate) {
#ifdef __ANDROID__
  if (*delegate) {
    TfLiteNnapiDelegateDelete((*delegate)->delegate);
    delete *delegate;
  }
#endif
  *delegate = 0;
}

#if defined(__ANDROID__) && !defined(WITHOUT_GPU_DELEGATE)
static void tfeGpuDelegateV2Deleter(TfLiteDelegate* delegate) {
  TfLiteGpuDelegateV2Delete(delegate);
}
#endif

TfLiteDelegate* tfeGpuDelegateV2Create() {
#if defined(__ANDROID__) && !defined(WITHOUT_GPU_DELEGATE)
  TfLiteGpuDelegateOptionsV2 options = TfLiteGpuDelegateOptionsV2Default();
  return tfeTrackDelegate(TfLiteGpuDelegateV2Create(&options), tfeGpuDelegateV2Deleter);
#else
  return 0;
#endif
}

void tfeGpuDelegateV2Delete(TfLiteDelegate** delegate) {
  tfeTfLiteDelegateRelease(delegate);
}

#ifndef WITHOUT_XNNPACK
static void tfeXNNPackDelegateDeleter(TfLiteDelegate* delegate) {
  TfLiteXNNPackDelegateDelete(delegate);
}
#endif

TfLiteDelegate* tfeXNNPackDelegateCreateDefault() {
#ifndef WITHOUT_XNNPACK
  TfLiteXNNPackDelegateOptions opt = TfLiteXNNPackDelegateOptionsDefault();
  return tfeTrackDelegate(TfLiteXNNPackDelegateCreate(&opt), tfeXNNPackDelegateDeleter);
#else
  return 0;
#endif
}

TfLiteDelegate* tfeXNNPackDelegateCreate(int numThreads) {
#ifndef WITHOUT_XNNPACK
  TfLiteXNNPackDelegateOptions opt = TfLiteXNNPackDelegateOptionsDefault();
  opt.num_threads = tfeEffectiveNumThreads(numThreads);
  return tfeTrackDelegate(TfLiteXNNPackDelegateCreate(&opt), tfeXNNPackDelegateDeleter);
#else
  return 0;
#endif
}

// ---------------------------------------------------------------------------
// Version
// ---------------------------------------------------------------------------

const char* tfeGetLiteVersion() { return TfLiteVersion(); }
