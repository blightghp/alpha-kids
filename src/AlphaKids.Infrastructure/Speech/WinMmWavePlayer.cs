using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>
/// Low-latency Windows MME (<c>winmm.dll</c>) in-memory PCM16 WAV player with instant cancellation,
/// zero temp files, strict native-handle locking (CWE-362/CWE-416 hardened), System32 DLL pinning (CWE-427),
/// and graceful failure handling on headless/audio-less environments.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WinMmWavePlayer : IDisposable
{
    private const uint WaveMapper = 0xFFFFFFFF;
    private const uint CallbackNull = 0x00000000;
    private const uint WhdrDone = 0x00000001;

    private readonly object _sync = new();
    private IntPtr _hWaveOut;
    private volatile bool _stopRequested;
    private volatile bool _isPlaying;
    private volatile float _currentAmplitude;
    private bool _disposed;

    public bool IsPlaying => _isPlaying;

    /// <summary>Live normalized RMS envelope [0..1] of the currently playing voice frame (for beak/lip-sync, 0 B GC).</summary>
    public float CurrentAmplitude => _isPlaying ? _currentAmplitude : 0f;

    /// <summary>
    /// Plays a 16-bit PCM WAV buffer synchronously on the calling worker thread,
    /// returning immediately when <see cref="Stop"/> or <see cref="Dispose"/> is invoked.
    /// </summary>
    public void PlayBlocking(byte[] wavBytes, float volume, CancellationToken ct)
    {
        if (_disposed || ct.IsCancellationRequested || wavBytes is null || wavBytes.Length < 44)
        {
            return;
        }

        if (volume <= 0.001f)
        {
            // Respect silent volume cleanly (e.g. unit tests) without opening an audio device.
            return;
        }

        var scaled = VoiceProsodyDsp.ScalePcm16Volume(wavBytes, volume);
        if (!VoiceProsodyDsp.TryParsePcm16Wav(scaled, out var pcm) || pcm.Samples.Length == 0)
        {
            return;
        }

        var pcmBytes = new byte[pcm.Samples.Length * 2];
        Buffer.BlockCopy(pcm.Samples, 0, pcmBytes, 0, pcmBytes.Length);

        var format = new WaveFormatEx
        {
            FormatTag = 1,
            Channels = (ushort)pcm.Channels,
            SamplesPerSec = (uint)pcm.SampleRate,
            BitsPerSample = (ushort)pcm.BitsPerSample,
            BlockAlign = (ushort)(pcm.Channels * (pcm.BitsPerSample / 8)),
            AvgBytesPerSec = (uint)(pcm.SampleRate * pcm.Channels * (pcm.BitsPerSample / 8)),
            CbSize = 0,
        };

        IntPtr hWaveOut = IntPtr.Zero;
        GCHandle dataHandle = default;
        IntPtr headerPtr = IntPtr.Zero;
        var prepared = false;

        try
        {
            lock (_sync)
            {
                if (_disposed || ct.IsCancellationRequested)
                {
                    return;
                }

                _stopRequested = false;
                var openRes = WaveOutOpen(out hWaveOut, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, CallbackNull);
                if (openRes != 0 || hWaveOut == IntPtr.Zero)
                {
                    return;
                }

                _hWaveOut = hWaveOut;
                _isPlaying = true;
            }

            dataHandle = GCHandle.Alloc(pcmBytes, GCHandleType.Pinned);
            var headerSize = Marshal.SizeOf<WaveHdr>();
            headerPtr = Marshal.AllocHGlobal(headerSize);
            var hdr = new WaveHdr
            {
                DataPtr = dataHandle.AddrOfPinnedObject(),
                BufferLength = (uint)pcmBytes.Length,
                BytesRecorded = 0,
                User = IntPtr.Zero,
                Flags = 0,
                Loops = 0,
                Next = IntPtr.Zero,
                Reserved = IntPtr.Zero,
            };
            Marshal.StructureToPtr(hdr, headerPtr, false);

            lock (_sync)
            {
                if (_disposed || _stopRequested || ct.IsCancellationRequested || _hWaveOut != hWaveOut)
                {
                    return;
                }

                if (WaveOutPrepareHeader(hWaveOut, headerPtr, (uint)headerSize) != 0)
                {
                    return;
                }

                prepared = true;

                if (WaveOutWrite(hWaveOut, headerPtr, (uint)headerSize) != 0)
                {
                    return;
                }
            }

            // Poll WHDR_DONE flag cleanly at 6 ms cadence so Stop() aborts within a few milliseconds
            // and update the zero-allocation audio envelope tap for synchronized character beak/lip motion.
            var startTicks = Stopwatch.GetTimestamp();
            var invFreq = 1.0 / Stopwatch.Frequency;
            var totalFrames = pcm.Samples.Length / Math.Max(1, (int)pcm.Channels);
            var envWindow = Math.Max(64, pcm.SampleRate / 60);

            while (!_stopRequested && !ct.IsCancellationRequested && !_disposed)
            {
                var current = Marshal.PtrToStructure<WaveHdr>(headerPtr);
                if ((current.Flags & WhdrDone) != 0)
                {
                    break;
                }

                var elapsedSec = (Stopwatch.GetTimestamp() - startTicks) * invFreq;
                var frameIdx = (int)(elapsedSec * pcm.SampleRate);
                if (frameIdx >= 0 && frameIdx < totalFrames)
                {
                    var sampleStart = frameIdx * Math.Max(1, (int)pcm.Channels);
                    var sampleEnd = Math.Min(pcm.Samples.Length, sampleStart + envWindow);
                    double sq = 0.0;
                    for (var s = sampleStart; s < sampleEnd; s++)
                    {
                        var norm = pcm.Samples[s] * (1.0 / 32768.0);
                        sq += norm * norm;
                    }

                    var rms = MathF.Sqrt((float)(sq / Math.Max(1, sampleEnd - sampleStart)));
                    _currentAmplitude = Math.Clamp(rms * 3.8f, 0f, 1f);
                }

                Thread.Sleep(6);
            }
        }
        catch
        {
            // Never throw from audio playback.
        }
        finally
        {
            _isPlaying = false;
            _currentAmplitude = 0f;

            // Serialize reset + unprepare + close under _sync to eliminate any handle-use-after-close race with Stop()
            lock (_sync)
            {
                if (hWaveOut != IntPtr.Zero)
                {
                    try
                    {
                        if (_stopRequested || ct.IsCancellationRequested || _disposed)
                        {
                            _ = WaveOutReset(hWaveOut);
                        }

                        if (prepared && headerPtr != IntPtr.Zero)
                        {
                            _ = WaveOutUnprepareHeader(hWaveOut, headerPtr, (uint)Marshal.SizeOf<WaveHdr>());
                        }

                        if (_hWaveOut == hWaveOut)
                        {
                            _hWaveOut = IntPtr.Zero;
                        }

                        _ = WaveOutClose(hWaveOut);
                    }
                    catch
                    {
                        // Ignore native cleanup failure.
                    }
                }
            }

            if (headerPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(headerPtr);
            }

            if (dataHandle.IsAllocated)
            {
                dataHandle.Free();
            }
        }
    }

    public void Stop()
    {
        _stopRequested = true;
        lock (_sync)
        {
            if (_hWaveOut != IntPtr.Zero)
            {
                try
                {
                    _ = WaveOutReset(_hWaveOut);
                }
                catch
                {
                    // Ignore native reset failure.
                }
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatEx
    {
        public ushort FormatTag;
        public ushort Channels;
        public uint SamplesPerSec;
        public uint AvgBytesPerSec;
        public ushort BlockAlign;
        public ushort BitsPerSample;
        public ushort CbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr DataPtr;
        public uint BufferLength;
        public uint BytesRecorded;
        public IntPtr User;
        public uint Flags;
        public uint Loops;
        public IntPtr Next;
        public IntPtr Reserved;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winmm.dll", EntryPoint = "waveOutOpen")]
    private static extern int WaveOutOpen(
        out IntPtr phwo,
        uint uDeviceID,
        ref WaveFormatEx pwfx,
        IntPtr dwCallback,
        IntPtr dwInstance,
        uint fdwOpen);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winmm.dll", EntryPoint = "waveOutPrepareHeader")]
    private static extern int WaveOutPrepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winmm.dll", EntryPoint = "waveOutWrite")]
    private static extern int WaveOutWrite(IntPtr hwo, IntPtr pwh, uint cbwh);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winmm.dll", EntryPoint = "waveOutUnprepareHeader")]
    private static extern int WaveOutUnprepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winmm.dll", EntryPoint = "waveOutReset")]
    private static extern int WaveOutReset(IntPtr hwo);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winmm.dll", EntryPoint = "waveOutClose")]
    private static extern int WaveOutClose(IntPtr hwo);
}
