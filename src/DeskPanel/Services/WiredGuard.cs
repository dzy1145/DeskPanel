using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace DeskPanel.Services;

internal sealed class WiredGuardResult
{
    public bool Ok;
    public string Message = "";
}

/// <summary>
/// 一键屏蔽网线：先在普通权限下扫描物理有线网卡，再把名单交给管理员进程禁用。
/// 禁用/启用网卡必须管理员，失败会写入 wired-guard.log。
/// 状态文件记录本功能禁用的网卡 GUID/名称，恢复时只启用这些网卡。
/// </summary>
internal static class WiredGuard
{
    public static string StatePath => Path.Combine(Config.Dir, "wired-guard.json");

    public static bool IsBlocked => File.Exists(StatePath);

    private static string ScriptPath => Path.Combine(AppContext.BaseDirectory, "Scripts", "WiredGuard.ps1");
    private static string RequestPath => Path.Combine(Config.Dir, "wired-guard.request.json");

    public static Task<WiredGuardResult> SetBlockedAsync(bool block)
        => Task.Run(() => block ? Block() : Unblock());

    private static WiredGuardResult Block()
    {
        if (!CheckScript()) return ScriptMissing();

        try
        {
            Directory.CreateDirectory(Config.Dir);
            TryDelete(RequestPath);

            // 普通权限扫描：UAC 管理员进程里 Get-NetAdapter 在用户机器上实际返回过 0 个网卡，
            // 这里先拿到名单（已实测普通权限能看到以太网），再传到管理员进程去 Disable。
            int scan = RunPowerShellHidden($"-Action Scan -ScanFile \"{RequestPath}\"");
            if (scan == 2)
            {
                Log.Write("wired-guard: scan found no enabled wired adapter");
                return new WiredGuardResult { Message = "没有可屏蔽的有线网卡" };
            }
            if (scan != 0 || !File.Exists(RequestPath))
            {
                Log.Write($"wired-guard: scan failed exit={scan}");
                return new WiredGuardResult { Message = "扫描有线网卡失败，请看 wired-guard.log" };
            }

            int code = RunPowerShellElevated($"-Action Block -RequestFile \"{RequestPath}\"");
            return Map(code, block: true);
        }
        catch (Exception ex)
        {
            Log.Ex(ex);
            return new WiredGuardResult { Message = "网线操作失败，请看 wired-guard.log" };
        }
        finally
        {
            TryDelete(RequestPath);
        }
    }

    private static WiredGuardResult Unblock()
    {
        if (!CheckScript()) return ScriptMissing();
        try
        {
            int code = RunPowerShellElevated("-Action Unblock");
            return Map(code, block: false);
        }
        catch (Exception ex)
        {
            Log.Ex(ex);
            return new WiredGuardResult { Message = "恢复网线失败，请看 wired-guard.log" };
        }
    }

    private static WiredGuardResult Map(int code, bool block)
    {
        if (code == -2)
        {
            Log.Write("wired-guard: UAC cancelled");
            return new WiredGuardResult { Message = "已取消管理员授权，网线未改动" };
        }

        bool ok = code == 0 && (block ? IsBlocked : !IsBlocked);
        Log.Write($"wired-guard: {(block ? "Block" : "Unblock")} exit={code} ok={ok}");
        if (ok)
        {
            return new WiredGuardResult
            {
                Ok = true,
                Message = block ? "已屏蔽网线，流量改走 WiFi" : "已恢复网线",
            };
        }

        return new WiredGuardResult
        {
            Message = code switch
            {
                2 => block ? "没有可屏蔽的有线网卡" : "未找到上次屏蔽的网线记录",
                3 => "未获得管理员权限，网线未改动",
                4 => "网卡禁用/启用失败，请看 wired-guard.log",
                5 => "网线状态文件损坏，已清理，请重试",
                6 => "网线请求文件损坏，请重试",
                _ => "网线操作未完成，请看 wired-guard.log",
            },
        };
    }

    private static bool CheckScript() => File.Exists(ScriptPath);

    private static WiredGuardResult ScriptMissing()
    {
        Log.Write("wired-guard: script missing: " + ScriptPath);
        return new WiredGuardResult { Message = "缺少 WiredGuard 脚本，未修改网线" };
    }

    private static int RunPowerShellHidden(string actionArgs)
    {
        var psi = new ProcessStartInfo("powershell.exe")
        {
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{ScriptPath}\" {actionArgs}",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        using var process = Process.Start(psi);
        if (process == null) return -1;
        process.WaitForExit();
        return process.ExitCode;
    }

    private static int RunPowerShellElevated(string actionArgs)
    {
        try
        {
            var psi = new ProcessStartInfo("powershell.exe")
            {
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{ScriptPath}\" {actionArgs}",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            using var process = Process.Start(psi);
            if (process == null) return -1;
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return -2;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch { }
    }
}
