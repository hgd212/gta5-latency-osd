using System.Diagnostics;
using System.Windows.Forms;

namespace GtaLatencyOsd;

/// <summary>
/// 通过计划任务实现“开机自启（管理员权限、无 UAC 弹窗）”。
/// </summary>
internal static class AutostartManager
{
    public const string TaskName = "GtaLatencyOsd";

    public static bool IsEnabled()
    {
        var r = Run($"/query /tn \"{TaskName}\"");
        return r.exitCode == 0;
    }

    public static bool Enable()
    {
        string exe = Application.ExecutablePath;
        // /rl HIGHEST：以最高权限运行，登录时不弹 UAC；/delay：等网络就绪
        string args = string.Format(
            "/create /tn \"{0}\" /tr \"\\\"{1}\\\"\" /sc onlogon /rl HIGHEST /delay 0000:15 /f",
            TaskName, exe);
        var r = Run(args);
        Program.Log($"autostart enable exit={r.exitCode} out={r.output}");
        return r.exitCode == 0;
    }

    public static bool Disable()
    {
        var r = Run($"/delete /tn \"{TaskName}\" /f");
        Program.Log($"autostart disable exit={r.exitCode} out={r.output}");
        return r.exitCode == 0 || r.output.Contains("不存在", StringComparison.OrdinalIgnoreCase)
                                || r.output.Contains("does not exist", StringComparison.OrdinalIgnoreCase);
    }

    private static (int exitCode, string output) Run(string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi);
            if (p == null) return (-1, "start failed");
            string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(8000);
            return (p.HasExited ? p.ExitCode : -1, output.Trim());
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }
}
