using System.Windows;
using RealnessDesktop.Audio;
using RealnessDesktop.Transport;

namespace RealnessDesktop;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Built-in UAC elevation helper for toggling Windows Hands-Free Telephony (HFP/HSP):
        // realness 2.2.exe --set-hfp <rawBtAddrUlong> <0|1>
        if (e.Args.Length == 3 && e.Args[0] == "--set-hfp" &&
            ulong.TryParse(e.Args[1], out var btAddr) &&
            (e.Args[2] == "0" || e.Args[2] == "1"))
        {
            bool enable = e.Args[2] == "1";
            var (ok, _, err) = WindowsBluetoothTransport.SetHandsFreeState(btAddr, enable);
            Shutdown(ok ? 0 : (int)(err == 0 ? 1 : err));
            return;
        }

        // Built-in UAC elevation helper for restarting Windows Audio (Audiosrv) to apply Mono Audio immediately:
        if (e.Args.Length == 1 && e.Args[0] == "--restart-audiosrv")
        {
            var (ok, _, err) = WindowsMonoAudio.RestartAudioService();
            Shutdown(ok ? 0 : (err == 0 ? 1 : err));
            return;
        }

        // Smoke-test exit flag for automated local build verification
        if (e.Args.Length == 1 && e.Args[0] == "--smoke-test")
        {
            var win = new MainWindow();
            win.ShowInTaskbar = false;
            win.Opacity = 0;
            win.Show();
            win.Close();
            Shutdown(0);
            return;
        }

        base.OnStartup(e);

        string? startupAction = null;
        ulong startupAddr = 0;
        bool startupFlag = false;

        // One-time-per-session UAC handoff: relaunch elevated, apply HFP/Mono, and stay elevated for the session
        if (e.Args.Length == 3 && e.Args[0] == "--elevate-hfp" &&
            ulong.TryParse(e.Args[1], out var elevAddr) &&
            (e.Args[2] == "0" || e.Args[2] == "1"))
        {
            startupAction = "hfp";
            startupAddr = elevAddr;
            startupFlag = e.Args[2] == "1";
        }
        else if (e.Args.Length == 2 && e.Args[0] == "--elevate-mono" &&
                 (e.Args[1] == "0" || e.Args[1] == "1"))
        {
            startupAction = "mono";
            startupFlag = e.Args[1] == "1";
        }

        var main = new MainWindow(startupAction, startupAddr, startupFlag);
        MainWindow = main;
        main.Show();
    }
}
