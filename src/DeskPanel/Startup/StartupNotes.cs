using System.IO;

namespace DeskPanel.Startup;

internal static class StartupNotes
{
    public static string Describe(StartupItem item)
    {
        if (!string.IsNullOrEmpty(item.PackagedFamily))
            return item.PackagedFamily.Split('_')[0].ToLowerInvariant() switch
            {
                "advancedmicrodevicesinc-2.amdradeonsoftware" => "AMD 显卡管理软件的后台组件，用于显卡设置和游戏内叠加显示。关闭自启不会卸载显卡驱动。",
                "controlcenter3" => "电脑厂商控制中心的托盘程序，用来快速打开设备设置。",
                "microsoftwindows.crossdevice" => "Windows 跨设备体验组件，用于让电脑与手机协同工作。",
                "openai.codex" => "OpenAI 的编程助手，可以读写项目文件、运行命令和检查代码。",
                _ => $"登录后启动应用任务 {item.PackagedTask}。\n应用包：{item.PackagedFamily}"
            };

        // 只取可执行文件名，不展示命令行参数，也不执行启动命令。
        string command = item.Command.TrimStart();
        int end = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        string file = Path.GetFileName(end < 0 ? command.Split(' ')[0].Trim('"') : command[..(end + 4)]);
        return file.ToLowerInvariant() switch
        {
            "windows_startup.exe" when item.Name == "闪连 VPN" => "闪连 VPN 的启动程序，登录 Windows 后打开 VPN 客户端。",
            "deepseek-whale-pet.exe" => "DeepSeek 桌面鲸鱼宠物，负责在桌面显示和互动。",
            "deskpanel.exe" => "桌面右侧的监控面板，显示硬件状态、额度和启动项。关闭后需要手动打开面板。",
            "gameviewer.exe" => "网易 UU 远程，用于从手机或另一台电脑远程操作这台电脑。",
            "lghub_system_tray.exe" => "罗技 G HUB 的托盘程序，用来管理鼠标、键盘等外设的按键、灯光和配置。",
            "mchose hub watcher.exe" => "迈从外设管理软件的后台程序，用来检测鼠标、键盘等设备。",
            "firefox.exe" => "火狐浏览器。登录 Windows 时自动启动浏览器。",
            "onedrive.exe" => "微软网盘，自动同步电脑和云端文件。关闭自启后，同步要等 OneDrive 运行才会开始。",
            "qq.exe" => "腾讯 QQ 桌面客户端，用来接收消息和通话。",
            "steam.exe" => "Steam 游戏客户端，管理游戏库、下载更新和好友消息。",
            "weixin.exe" or "wechat.exe" => "电脑版微信，用来收发消息、文件和接听通话。",
            _ when !string.IsNullOrEmpty(item.LinkPath) => $"登录后打开启动文件夹中的 {Path.GetFileName(item.LinkPath)}。",
            _ => $"登录后运行 {file}，具体用途未知。"
        };
    }
}