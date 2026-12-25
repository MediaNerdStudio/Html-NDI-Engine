using System.IO;

namespace HtmlNdiEngine.Engine;

public static class NdiRuntime
{
    private static bool _checked;

    /// <summary>
    /// NDILibDotNetCoreBase resolves Processing.NDI.Lib.x64.dll through the
    /// process PATH. NDI Tools installs it under its own Runtime directory, so
    /// prepend that directory when a normal install is present.
    /// </summary>
    public static void AddInstalledRuntimeToPath()
    {
        if (_checked)
        {
            return;
        }

        _checked = true;
        var runtime = FindRuntimeDirectory();
        if (runtime is null)
        {
            return;
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        if (!path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(p => p.TrimEnd('\\', '/').Equals(runtime.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)))
        {
            Environment.SetEnvironmentVariable("PATH", runtime + Path.PathSeparator + path);
        }
    }

    private static string? FindRuntimeDirectory()
    {
        var arch = Environment.Is64BitProcess ? "x64" : "x86";
        var file = $"Processing.NDI.Lib.{arch}.dll";

        foreach (var dir in CandidateDirectories())
        {
            try
            {
                if (File.Exists(Path.Combine(dir, file)) || File.Exists(Path.Combine(dir, "NDILib.dll")))
                {
                    return dir;
                }
            }
            catch { }
        }

        return null;
    }

    private static IEnumerable<string> CandidateDirectories()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        foreach (var dir in new[]
        {
            Environment.GetEnvironmentVariable("NDI_RUNTIME_DIR"),
            Environment.GetEnvironmentVariable("NDILIB_DIR"),
            Path.Combine(programFiles, "NDI", "NDI 6 Tools", "Runtime"),
            Path.Combine(programFiles, "NDI", "NDI 6 Runtime"),
            Path.Combine(programFiles, "NDI", "NDI 5 Tools", "Runtime"),
            Path.Combine(programFiles, "NDI", "NDI 5 Runtime"),
        })
        {
            if (!string.IsNullOrWhiteSpace(dir))
            {
                yield return dir;
            }
        }
    }
}
