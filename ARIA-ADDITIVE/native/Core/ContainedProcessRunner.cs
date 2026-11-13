using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Aria.Additive.Core;

public sealed record VerifiedProgram(string Executable, IReadOnlyDictionary<string, string> Files);

public sealed class ContainedProcessRunner(VerifiedProgram gate)
{
    public async Task<ProcessOutcome> RunAsync(WorkerLaunch launch, ProcessLimits limits, CancellationToken cancellationToken)
    {
        if (limits.Timeout <= TimeSpan.Zero || limits.Timeout > TimeSpan.FromMinutes(10) || limits.MaximumOutputBytes is < 1 or > 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(limits));
        cancellationToken.ThrowIfCancellationRequested();
        if (!Path.IsPathFullyQualified(gate.Executable) || !Path.IsPathFullyQualified(launch.Executable) ||
            !Path.IsPathFullyQualified(launch.WorkingDirectory) || launch.Arguments.Length > 64)
            throw new PolicyException("PROCESS_REJECTED", "Недопустимая конфигурация процесса.");
        using var gateLease = await ProgramLease.OpenAsync(gate, [Path.GetFileName(gate.Executable), "Aria.Additive.WorkerGate.dll", "Aria.Additive.Core.dll",
            "Aria.Additive.Contracts.dll", "Aria.Additive.WorkerGate.deps.json", "Aria.Additive.WorkerGate.runtimeconfig.json"], cancellationToken).ConfigureAwait(false);
        var packet = JsonSerializer.Serialize(launch, BridgeProtocol.Json);
        if (Encoding.UTF8.GetByteCount(packet) > 16 * 1024) throw new PolicyException("PROCESS_REJECTED", "Слишком много аргументов.");
        using var job = new WindowsJob(limits);
        using var timeout = new CancellationTokenSource(limits.Timeout);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        using var process = new Process { StartInfo = new ProcessStartInfo(gate.Executable) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = launch.WorkingDirectory
        } };
        process.StartInfo.Environment.Clear();
        process.StartInfo.Environment["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        process.StartInfo.Environment["TEMP"] = launch.WorkingDirectory;
        process.StartInfo.Environment["TMP"] = launch.WorkingDirectory;
        process.StartInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        if (!process.Start()) throw new PolicyException("PROCESS_START", "Не удалось создать worker.");
        Task<byte[]>? stdout = null;
        Task<byte[]>? stderr = null;
        var remaining = limits.MaximumOutputBytes;
        try
        {
            job.Assign(process.SafeHandle);
            async Task<byte[]> Drain(Stream stream)
            {
                using var result = new MemoryStream();
                var buffer = new byte[4096];
                while (true)
                {
                    var count = await stream.ReadAsync(buffer, stop.Token).ConfigureAwait(false);
                    if (count == 0) return result.ToArray();
                    if (Interlocked.Add(ref remaining, -count) < 0) throw new PolicyException("OUTPUT_LIMIT", "Worker превысил лимит вывода.");
                    await result.WriteAsync(buffer.AsMemory(0, count), stop.Token).ConfigureAwait(false);
                }
            }
            stdout = Drain(process.StandardOutput.BaseStream);
            stderr = Drain(process.StandardError.BaseStream);
            await process.StandardInput.WriteLineAsync(packet.AsMemory(), stop.Token).ConfigureAwait(false);
            process.StandardInput.Close();
            var exit = process.WaitForExitAsync(stop.Token);
            var pending = new List<Task> { exit, stdout, stderr };
            while (pending.Count > 0)
            {
                var completed = await Task.WhenAny(pending).ConfigureAwait(false);
                await completed.ConfigureAwait(false);
                pending.Remove(completed);
            }
            return new ProcessOutcome(process.ExitCode, await stdout.ConfigureAwait(false), await stderr.ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        { throw new PolicyException("PROCESS_TIMEOUT", "Превышено время выполнения worker."); }
        finally
        {
            stop.Cancel();
            job.Terminate();
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            if (!process.HasExited) await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            if (stdout is not null && stderr is not null)
                try { await Task.WhenAll(stdout, stderr).ConfigureAwait(false); }
                catch (Exception error) when (error is OperationCanceledException or PolicyException or IOException) { }
        }
    }
}
