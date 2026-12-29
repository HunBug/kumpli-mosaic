using System.Diagnostics;
using System.Globalization;

namespace Mosaic.Worker;

public interface IGpuProbe
{
    /// <summary>Free memory of the GPU with the most free memory, or null when this machine has no usable GPU.</summary>
    int? FreeMemoryMb();
}

/// <summary>Asks nvidia-smi. No nvidia-smi, or an error from it, means "no GPU here".</summary>
public sealed class NvidiaSmiProbe : IGpuProbe
{
    private bool _absent;

    public int? FreeMemoryMb()
    {
        if (_absent) return null;
        try
        {
            using var process = Process.Start(new ProcessStartInfo("nvidia-smi", "--query-gpu=memory.free --format=csv,noheader,nounits")
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            });
            if (process is null) return null;
            var output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(5000) || process.ExitCode != 0) return null;
            var values = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => int.TryParse(line, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mb) ? mb : (int?)null)
                .Where(mb => mb is not null).ToList();
            return values.Count == 0 ? null : values.Max();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            _absent = true;   // not installed: do not look again
            return null;
        }
    }
}
