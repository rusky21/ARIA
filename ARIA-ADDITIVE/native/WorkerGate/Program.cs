using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Aria.Additive.Core;

try
{
    if (!OperatingSystem.IsWindows()) return 72;
    using var startup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var input = Console.OpenStandardInput();
    using var packet = new MemoryStream();
    var one = new byte[1];
    while (await input.ReadAsync(one, startup.Token) == 1 && one[0] != '\n')
    {
        if (packet.Length >= 16 * 1024) return 73;
        packet.WriteByte(one[0]);
    }
    if (!IsProcessInJob(GetCurrentProcess(), IntPtr.Zero, out var contained) || !contained) return 72;
    var launch = JsonSerializer.Deserialize<WorkerLaunch>(packet.ToArray(), BridgeProtocol.Json);
    if (launch is null || !Path.IsPathFullyQualified(launch.Executable) || !File.Exists(launch.Executable) ||
        !Path.IsPathFullyQualified(launch.WorkingDirectory) || launch.Arguments.Length > 64) return 74;
    var info = new ProcessStartInfo(launch.Executable) { UseShellExecute = false, CreateNoWindow = true,
        WorkingDirectory = launch.WorkingDirectory, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var argument in launch.Arguments) info.ArgumentList.Add(argument);
    info.Environment.Clear();
    info.Environment["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    info.Environment["TEMP"] = launch.WorkingDirectory;
    info.Environment["TMP"] = launch.WorkingDirectory;
    info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
    using var child = Process.Start(info);
    if (child is null) return 75;
    var output = child.StandardOutput.BaseStream.CopyToAsync(Console.OpenStandardOutput());
    var error = child.StandardError.BaseStream.CopyToAsync(Console.OpenStandardError());
    await child.WaitForExitAsync();
    await Task.WhenAll(output, error);
    return child.ExitCode;
}
catch { return 76; }

[DllImport("kernel32.dll")]
static extern IntPtr GetCurrentProcess();
[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
static extern bool IsProcessInJob(IntPtr process, IntPtr job, [MarshalAs(UnmanagedType.Bool)] out bool result);
