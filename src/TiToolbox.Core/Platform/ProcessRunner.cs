using System.Diagnostics;

namespace TiToolbox.Core.Platform;

public sealed record ProcessResult(int ExitCode, string Output);

public static class ProcessRunner
{
    /// <summary>Runs a hidden console program and returns its exit code and combined output.</summary>
    public static async Task<ProcessResult> RunAsync(string fileName, IEnumerable<string> arguments, TimeSpan? timeout = null)
    {
        ProcessStartInfo start = new(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);

        using Process process = Process.Start(start) ?? throw new InvalidOperationException(Language.Loc.F("{0} did not start.", fileName));
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource limit = new(timeout ?? Timeout.InfiniteTimeSpan);
        try
        {
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException(Language.Loc.F("{0} took too long and was stopped.", Path.GetFileName(fileName)));
        }
        return new ProcessResult(process.ExitCode, (await output.ConfigureAwait(false) + await error.ConfigureAwait(false)).Trim());
    }

    /// <summary>Runs a System32 program and throws with its output when it fails.</summary>
    public static void RunSystem(string program, params string[] arguments)
    {
        string path = Path.Combine(Environment.SystemDirectory, program);
        ProcessResult result = RunAsync(path, arguments, TimeSpan.FromSeconds(60)).GetAwaiter().GetResult();
        if (result.ExitCode != 0)
            throw new InvalidOperationException(Language.Loc.F("{0} failed ({1}). {2}", program, result.ExitCode, result.Output).Trim());
    }

    public static void RunPowerShell(string script)
    {
        RunSystem(@"WindowsPowerShell\v1.0\powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
            "$ErrorActionPreference='Stop'; " + script);
    }
}
