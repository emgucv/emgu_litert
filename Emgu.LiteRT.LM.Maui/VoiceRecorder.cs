//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.LM.Agents.Audio;

namespace Emgu.LiteRT.LM.Maui
{
    /// <summary>
    /// Records from the microphone into a WAV file in memory (16 kHz, mono, 16-bit PCM), a format LiteRT-LM's
    /// audio decoder (miniaudio) reads and the sample rate Gemma 4's audio encoder works at. MAUI has no
    /// recorder of its own, so each platform uses its native API: AVAudioRecorder on iOS / Mac Catalyst,
    /// AudioRecord on Android and, on Windows, <see cref="MicrophoneSoundSource"/>'s AudioGraph.
    /// <para>
    /// The app must declare microphone access: <c>android.permission.RECORD_AUDIO</c> in AndroidManifest.xml,
    /// <c>NSMicrophoneUsageDescription</c> in Info.plist (iOS, Mac Catalyst), the <c>microphone</c> capability on Windows.
    /// Recordings go through <see cref="MicrophoneGate"/>. As an <see cref="IVoiceInput"/> it can feed a voice chat
    /// (Emgu.LiteRT.LM.Agents' <c>VoiceActivityDetector</c> reads <see cref="ReadLevelDb"/>).
    /// </para>
    /// </summary>
    public sealed class VoiceRecorder : IVoiceInput
    {
        /// <summary>The recordings' sample rate: 16 kHz.</summary>
        public const int SampleRate = 16000;

        /// <summary>True while recording.</summary>
        public bool IsRecording { get; private set; }

        /// <summary>
        /// Whether <see cref="ReadLevelDb"/> measures the microphone, which voice conversations need to hear when speech
        /// starts and ends: everywhere since Windows records through an AudioGraph (2026-11-23; its MediaCapture recorder
        /// wrote straight to a stream).
        /// </summary>
        public static bool SupportsLevel => true;

        /// <summary>
        /// The microphone's level (dBFS) since the last call, while recording; very negative when quiet.
        /// </summary>
        /// <returns>The level in dBFS; -160 when not recording</returns>
        public double ReadLevelDb()
        {
            if (!IsRecording)
                return -160;
#if IOS || MACCATALYST
            AVFoundation.AVAudioRecorder recorder = _recorder;
            if (recorder == null)
                return -160;
            recorder.UpdateMeters();
            return recorder.AveragePower(0);
#elif ANDROID || WINDOWS
            lock (_levelLock)
            {
                // No samples since the last call: the level hasn't changed (it isn't silence).
                if (_sampleCount > 0)
                    _lastLevel = VoiceActivityDetector.LevelDb(_sumOfSquares, _sampleCount);
                _sumOfSquares = 0;
                _sampleCount = 0;
                return _lastLevel;
            }
#else
            return -160;
#endif
        }

        /// <summary>
        /// Whether replies are heard through headphones (wired, USB or Bluetooth), so the microphone doesn't pick them up
        /// and the user can interrupt a reply by speaking. False where it can't be told.
        /// </summary>
        /// <returns>True when headphones are connected; false when not, or where it can't be told</returns>
        public static bool HeadphonesConnected()
        {
            try
            {
#if IOS || MACCATALYST
                foreach (AVFoundation.AVAudioSessionPortDescription port in AVFoundation.AVAudioSession.SharedInstance().CurrentRoute.Outputs)
                {
                    string type = port.PortType?.ToString();
                    if (type == AVFoundation.AVAudioSession.PortHeadphones.ToString()
                        || type == AVFoundation.AVAudioSession.PortBluetoothA2DP.ToString()
                        || type == AVFoundation.AVAudioSession.PortBluetoothHfp.ToString()
                        || type == AVFoundation.AVAudioSession.PortBluetoothLE.ToString())
                        return true;
                }
#elif ANDROID
                var audio = (Android.Media.AudioManager)Android.App.Application.Context.GetSystemService(Android.Content.Context.AudioService);
                foreach (Android.Media.AudioDeviceInfo device in audio.GetDevices(Android.Media.GetDevicesTargets.Outputs))
                {
                    switch (device.Type)
                    {
                        case Android.Media.AudioDeviceType.WiredHeadphones:
                        case Android.Media.AudioDeviceType.WiredHeadset:
                        case Android.Media.AudioDeviceType.UsbHeadset:
                        case Android.Media.AudioDeviceType.BluetoothA2dp:
                        case Android.Media.AudioDeviceType.BluetoothSco:
                        case Android.Media.AudioDeviceType.BleHeadset:
                            return true;
                    }
                }
#endif
            }
            catch (Exception)
            {
            }
            return false;
        }

        /// <summary>
        /// Ask for the microphone permission (the first time) and start recording.
        /// </summary>
        /// <returns>False if the permission was denied</returns>
        public async Task<bool> StartAsync()
        {
            if (IsRecording)
                return true;
            PermissionStatus status = await Permissions.CheckStatusAsync<Permissions.Microphone>();
            if (status != PermissionStatus.Granted)
                status = await Permissions.RequestAsync<Permissions.Microphone>();
            if (status != PermissionStatus.Granted)
                return false;

            // An app's always-on listener lets go of the microphone first.
            await MicrophoneGate.EnterAsync();
            try { await StartPlatformAsync(); }
            catch
            {
                MicrophoneGate.Exit();
#if IOS || MACCATALYST
                _recorder?.Dispose();
                _recorder = null;
                if (_path != null) File.Delete(_path);
#endif
                throw;
            }
            IsRecording = true;
            return true;
        }

        /// <summary>
        /// Stop recording.
        /// </summary>
        /// <returns>The recording as a WAV file</returns>
        public async Task<byte[]> StopAsync()
        {
            if (!IsRecording)
                return null;
            IsRecording = false;
            try { return await StopPlatformAsync(); }
            finally { MicrophoneGate.Exit(); }
        }

#if IOS || MACCATALYST
        private AVFoundation.AVAudioRecorder _recorder;
        private string _path;

        private Task StartPlatformAsync()
        {
            AVFoundation.AVAudioSession session = AVFoundation.AVAudioSession.SharedInstance();
            // DefaultToSpeaker: on iPhone, read-aloud replies play through the speaker, not the earpiece.
            Foundation.NSError error = session.SetCategory(AVFoundation.AVAudioSessionCategory.PlayAndRecord,
                AVFoundation.AVAudioSessionCategoryOptions.DefaultToSpeaker);
            if (error != null)
                throw new InvalidOperationException(error.LocalizedDescription);
            session.SetActive(true, out error);
            if (error != null)
                throw new InvalidOperationException(error.LocalizedDescription);

            // The .wav extension makes AVAudioRecorder write a WAV file.
            _path = Path.Combine(Path.GetTempPath(), "voice_" + Guid.NewGuid().ToString("N") + ".wav");
            var settings = new AVFoundation.AudioSettings
            {
                Format = AudioToolbox.AudioFormatType.LinearPCM,
                SampleRate = SampleRate,
                NumberChannels = 1,
                LinearPcmBitDepth = 16,
                LinearPcmFloat = false,
                LinearPcmBigEndian = false
            };
            _recorder = AVFoundation.AVAudioRecorder.Create(Foundation.NSUrl.FromFilename(_path), settings, out error);
            if (_recorder == null || error != null)
                throw new InvalidOperationException(error?.LocalizedDescription ?? "Could not create the audio recorder.");
            _recorder.MeteringEnabled = true;
            if (!_recorder.Record())
            {
                _recorder.Dispose();
                _recorder = null;
                throw new InvalidOperationException("Could not start recording.");
            }
            return Task.CompletedTask;
        }

        private Task<byte[]> StopPlatformAsync()
        {
            _recorder.Stop();
            _recorder.Dispose();
            _recorder = null;
            try { return Task.FromResult(File.ReadAllBytes(_path)); }
            finally { File.Delete(_path); _path = null; }
        }
#elif ANDROID
        private Android.Media.AudioRecord _record;
        private MemoryStream _pcm;
        private Task _readLoop;
        private volatile bool _reading;

        private Task StartPlatformAsync()
        {
            int minBuffer = Android.Media.AudioRecord.GetMinBufferSize(SampleRate, Android.Media.ChannelIn.Mono, Android.Media.Encoding.Pcm16bit);
            int bufferSize = Math.Max(minBuffer, SampleRate / 5 * 2); // at least 200 ms
            // Read 20 ms at a time, so ReadLevelDb (every 50 ms in a voice chat) always has new samples: reading the
            // whole buffer at once left it three calls in four with none.
            int chunkSize = SampleRate / 50 * 2;
            _record = new Android.Media.AudioRecord(Android.Media.AudioSource.Mic, SampleRate, Android.Media.ChannelIn.Mono,
                Android.Media.Encoding.Pcm16bit, bufferSize * 2);
            if (_record.State != Android.Media.State.Initialized)
            {
                _record.Release();
                _record = null;
                throw new InvalidOperationException("Could not open the microphone.");
            }
            _pcm = new MemoryStream();
            _reading = true;
            _record.StartRecording();
            Android.Media.AudioRecord record = _record;
            MemoryStream pcm = _pcm;
            _readLoop = Task.Run(() =>
            {
                byte[] buffer = new byte[chunkSize];
                while (_reading)
                {
                    int read = record.Read(buffer, 0, buffer.Length);
                    if (read > 0)
                    {
                        pcm.Write(buffer, 0, read);
                        double sum = 0;
                        for (int i = 0; i + 1 < read; i += 2)
                        {
                            short sample = (short)(buffer[i] | (buffer[i + 1] << 8));
                            sum += (double)sample * sample;
                        }
                        lock (_levelLock)
                        {
                            _sumOfSquares += sum;
                            _sampleCount += read / 2;
                        }
                    }
                    else if (read < 0)
                        break;
                }
            });
            return Task.CompletedTask;
        }

        private async Task<byte[]> StopPlatformAsync()
        {
            _reading = false;
            _record.Stop();
            await _readLoop;
            _record.Release();
            _record = null;
            byte[] wav = ToWav(_pcm.ToArray());
            _pcm = null;
            return wav;
        }
#elif WINDOWS
        private MicrophoneSoundSource _source;
        private MemoryStream _pcm;

        // The microphone through MicrophoneSoundSource (an AudioGraph giving 16 kHz mono floats, 10 ms at a time on the graph's
        // thread), kept as 16-bit PCM and measured for ReadLevelDb.
        private async Task StartPlatformAsync()
        {
            _pcm = new MemoryStream();
            _source = new MicrophoneSoundSource();
            _source.Samples += OnSamples;
            bool started;
            try { started = await _source.StartAsync(); }
            catch { DropSource(); throw; }
            if (!started)
            {
                DropSource();
                throw new UnauthorizedAccessException("The microphone is off for this app: turn it on in Settings > Privacy & security > Microphone.");
            }
        }

        private void OnSamples(float[] samples)
        {
            byte[] bytes = new byte[samples.Length * 2];
            double sum = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                short sample = (short)Math.Round(Math.Clamp(samples[i], -1f, 1f) * 32767f);
                bytes[2 * i] = (byte)sample;
                bytes[2 * i + 1] = (byte)(sample >> 8);
                sum += (double)sample * sample;
            }
            lock (_levelLock)
            {
                _pcm?.Write(bytes, 0, bytes.Length);
                _sumOfSquares += sum;
                _sampleCount += samples.Length;
            }
        }

        private void DropSource()
        {
            if (_source == null) return;
            _source.Samples -= OnSamples;
            _source.Dispose();
            _source = null;
        }

        private async Task<byte[]> StopPlatformAsync()
        {
            await _source.StopAsync();
            DropSource();
            byte[] pcm;
            lock (_levelLock)
            {
                pcm = _pcm.ToArray();
                _pcm = null;
                _sumOfSquares = 0;
                _sampleCount = 0;
                _lastLevel = -160;
            }
            return ToWav(pcm);
        }
#endif

#if ANDROID || WINDOWS
        private readonly object _levelLock = new object();
        private double _sumOfSquares;
        private int _sampleCount;
        private double _lastLevel = -160;

        // A canonical 44-byte WAV header followed by the 16-bit mono PCM samples.
        private static byte[] ToWav(byte[] pcm)
        {
            using MemoryStream wav = new MemoryStream(44 + pcm.Length);
            using BinaryWriter writer = new BinaryWriter(wav);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + pcm.Length);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);                // fmt chunk size
            writer.Write((short)1);          // PCM
            writer.Write((short)1);          // mono
            writer.Write(SampleRate);
            writer.Write(SampleRate * 2);    // byte rate
            writer.Write((short)2);          // block align
            writer.Write((short)16);         // bits per sample
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            writer.Write(pcm.Length);
            writer.Write(pcm);
            writer.Flush();
            return wav.ToArray();
        }
#endif
    }
}
