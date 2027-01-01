using System.Threading;

namespace LyriSync.App;

internal static class Program
{
#if DEBUG
    public static string? DebugBrowserArguments { get; private set; }
#endif

    [STAThread]
    private static void Main(string[] args)
    {
#if DEBUG
        // Developer hook: lets a local QA harness attach through Chrome DevTools Protocol.
        // Normal launches never set this, so the WebView is not exposed on a debug port.
        var debugPortArg = args.FirstOrDefault(
            a => a.StartsWith("--debug-port=", StringComparison.OrdinalIgnoreCase));
        if (debugPortArg is not null && int.TryParse(debugPortArg["--debug-port=".Length..], out var debugPort))
        {
            DebugBrowserArguments = $"--remote-debugging-port={debugPort}";
        }

#endif
        using var mutex = new Mutex(true, @"Local\LyriSync.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "LyriSync 已经在运行。请切换到已打开的窗口，或从任务栏恢复它。",
                "LyriSync",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }
}
