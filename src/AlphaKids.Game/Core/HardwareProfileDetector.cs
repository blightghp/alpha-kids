using System.Runtime.InteropServices;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Game.Core;

/// <summary>
/// Safely inspects host RAM, CPU cores, and local OpenGL GPU strings (<c>GL_RENDERER</c>, <c>GL_VENDOR</c>,
/// <c>GL_VERSION</c>) after context creation so Alpha Kids automatically selects the optimal graphics tier
/// (<see cref="GraphicsQualityTier.Low"/> through <see cref="GraphicsQualityTier.Ultra"/>, with
/// <see cref="GraphicsQualityTier.Medium"/> as the 8 GB RAM / integrated GPU baseline — ADR-0011).
/// </summary>
public static class HardwareProfileDetector
{
    private const uint GlVendor = 0x1F00;
    private const uint GlRenderer = 0x1F01;
    private const uint GlVersion = 0x1F02;

    public static double GetTotalSystemRamGb()
    {
        try
        {
            var bytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            if (bytes > 0)
            {
                return bytes / (1024.0 * 1024.0 * 1024.0);
            }
        }
        catch
        {
            // Fallback conservatively to 8 GB.
        }

        return 8.0;
    }

    public static HardwareCapabilities DetectAfterWindowInit()
    {
        var ramGb = GetTotalSystemRamGb();
        var cores = Math.Max(1, Environment.ProcessorCount);
        var gpuRenderer = TryReadGlString(GlRenderer);
        var gpuVendor = TryReadGlString(GlVendor);
        var glVersion = TryReadGlString(GlVersion);
        return new HardwareCapabilities(ramGb, cores, gpuRenderer, gpuVendor, glVersion);
    }

    private static string TryReadGlString(uint name)
    {
        if (!OperatingSystem.IsWindows())
            return string.Empty;

        try
        {
            var ptr = GlGetString(name);
            if (ptr != IntPtr.Zero)
            {
                var raw = Marshal.PtrToStringAnsi(ptr) ?? string.Empty;
                return raw.Length > 128 ? raw[..128] : raw;
            }
        }
        catch
        {
            // Graceful fallback: HardwareTierAdvisor treats empty string conservatively as BaselineIntegrated.
        }

        return string.Empty;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("opengl32.dll", EntryPoint = "glGetString")]
    private static extern IntPtr GlGetString(uint name);
}
