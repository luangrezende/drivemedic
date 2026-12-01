using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Overtune.Core.Ai;

/// <summary>The Ollama shipped next to the exe in portable mode (<c>ollama\ollama.exe</c>, the official zip layout).
/// It runs as a child of the app on its own port and keeps its models on the stick.</summary>
public sealed class BundledOllama
{
    public const string HostVariable = "OLLAMA_HOST";
    public const string ModelsVariable = "OLLAMA_MODELS";

    private static readonly Lazy<BundledOllama?> CurrentValue = new(() => TryCreate(PortableLayout.Current));

    private readonly PortableLayout layout;
    private readonly Func<ProcessStartInfo, Process?> launcher;
    private Process? process;

    private BundledOllama(PortableLayout layout, int port, Func<ProcessStartInfo, Process?> launcher)
    {
        this.layout = layout;
        Port = port;
        this.launcher = launcher;
    }

    /// <summary>Null outside portable mode or when the stick has no <c>ollama\ollama.exe</c>.</summary>
    public static BundledOllama? Current => CurrentValue.Value;

    public int Port { get; }

    public string Url => $"http://127.0.0.1:{Port}";

    public string ModelsDir => layout.ModelsDir;

    /// <param name="pickPort">Tests choose the port; by default the OS hands out a free one so an installed Ollama on
    /// 11434 never clashes.</param>
    /// <param name="launcher">Tests replace it; by default the child is tied to this process with a Job object.</param>
    public static BundledOllama? TryCreate(PortableLayout? layout, Func<int>? pickPort = null, Func<ProcessStartInfo, Process?>? launcher = null) =>
        layout is not null && File.Exists(layout.OllamaExe) ? new BundledOllama(layout, (pickPort ?? FreePort)(), launcher ?? JobObject.Start) : null;

    public ProcessStartInfo CreateStartInfo()
    {
        var info = new ProcessStartInfo(layout.OllamaExe, "serve")
        {
            WorkingDirectory = layout.OllamaDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.Environment[ModelsVariable] = layout.ModelsDir;
        info.Environment[HostVariable] = $"127.0.0.1:{Port}";
        foreach (var (name, value) in ProfileVariables(layout))
        {
            info.Environment[name] = value;
        }
        return info;
    }

    /// <summary>Profile folders of the child, all on the stick: "ollama serve" writes its identity key under the user
    /// profile, and temp files and GPU driver caches would otherwise land on the customer's PC. App data uses the
    /// layout Windows derives from USERPROFILE, so code that asks the shell (SHGetKnownFolderPath, as graphics
    /// drivers do) and code that reads the variables get the same folder on the stick.</summary>
    public static IReadOnlyList<(string Name, string Value)> ProfileVariables(PortableLayout layout)
    {
        var home = layout.OllamaHome;
        var temp = Path.Combine(home, "temp");
        return
        [
            ("USERPROFILE", home),
            ("HOME", home),
            ("LOCALAPPDATA", Path.Combine(home, "AppData", "Local")),
            ("APPDATA", Path.Combine(home, "AppData", "Roaming")),
            ("TEMP", temp),
            ("TMP", temp),
            ("CUDA_CACHE_PATH", Path.Combine(home, "cuda-cache")),
        ];
    }

    /// <summary>Starts the server unless this app already did and it is still alive.</summary>
    public void Start()
    {
        if (process is { HasExited: false })
        {
            return;
        }
        Directory.CreateDirectory(layout.ModelsDir);
        foreach (var (_, dir) in ProfileVariables(layout))
        {
            Directory.CreateDirectory(dir);
        }
        process = launcher(CreateStartInfo());
        if (process is not null)
        {
            // Output is redirected only so no console window appears; nobody reads it, so drain it to avoid a full pipe.
            process.OutputDataReceived += static (_, _) => { };
            process.ErrorDataReceived += static (_, _) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }
}

/// <summary>A Windows Job object with kill-on-close: the OS ends every process in it when the last handle closes,
/// which happens when this app ends, even if it crashes.</summary>
internal static partial class JobObject
{
    private const int ExtendedLimitInformation = 9;
    private const uint KillOnJobClose = 0x2000;

    // Never closed on purpose: the handle must live as long as the app.
    private static readonly Lazy<nint> Job = new(Create);

    public static Process? Start(ProcessStartInfo info)
    {
        var job = Job.Value;
        var process = Process.Start(info);
        if (process is null)
        {
            return null;
        }
        if (!AssignProcessToJobObject(job, process.Handle))
        {
            // Without the job the child could outlive the app: do not keep it.
            process.Kill(entireProcessTree: true);
            process.Dispose();
            throw new InvalidOperationException("Could not tie the local AI process to the app.");
        }
        return process;
    }

    private static nint Create()
    {
        var job = CreateJobObjectW(0, null);
        if (job == 0)
        {
            throw new InvalidOperationException("Could not create the Job object.");
        }
        var limits = new ExtendedLimits { BasicLimitFlags = KillOnJobClose };
        if (!SetInformationJobObject(job, ExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>()))
        {
            throw new InvalidOperationException("Could not configure the Job object.");
        }
        return job;
    }

    // Flattened JOBOBJECT_EXTENDED_LIMIT_INFORMATION (x64: 144 bytes); only the limit flags are used.
    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint BasicLimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateJobObjectW(nint attributes, string? name);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(nint job, int infoClass, ref ExtendedLimits info, uint size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(nint job, nint process);
}

/// <summary>What portable mode changes for the AI: where the server is and what may be started or installed.</summary>
public sealed record PortableAi(BundledOllama? Bundled)
{
    /// <summary>Null outside portable mode.</summary>
    public static PortableAi? Current { get; } = PortableLayout.Current is null ? null : new PortableAi(BundledOllama.Current);

    /// <summary>The address to talk to: the bundled server's own port in portable mode, otherwise the setting.</summary>
    public static string UrlFor(string configured) => UrlFor(configured, Current);

    public static string UrlFor(string configured, PortableAi? portable) => portable?.Bundled?.Url ?? configured;
}
