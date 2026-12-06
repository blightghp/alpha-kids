using System.Runtime.InteropServices;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Game.Core;

/// <summary>
/// Safely inspects host RAM, CPU cores, and OpenGL renderer string after context creation
/// so Alpha Kids automatically scales cleanly for 8 GB RAM integrated-GPU PCs (no dedicated GPU).
/// </summary>
public static class HardwareProfileDetector
{
    private const uint GlRenderer = 0x1F01;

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
        var gpu = TryReadGlRenderer();
        return new HardwareCapabilities(ramGb, cores, gpu);
    }

    private static string TryReadGlRenderer()
    {
        if (!OperatingSystem.IsWindows())
        {
            return string.Empty;
        }

        try
        {
            var ptr = GlGetString(GlRenderer);
            if (ptr != IntPtr.Zero)
            {
                return Marshal.PtrToStringAnsi(ptr) ?? string.Empty;
            }
        }
        catch
        {
            // Graceful fallback: HardwareTierAdvisor treats empty string conservatively as iGPU.
        }

        return string.Empty;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("opengl32.dll", EntryPoint = "glGetString")]
    private static extern IntPtr GlGetString(uint name);
}
