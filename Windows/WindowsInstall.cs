using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

// The launch check, preference clicks and job completion all run on the
// dispatcher. Capture consent once. A later opt-in applies on the next launch.
internal sealed class WindowsUpdateGate
{
    private enum State { Idle, Automatic, Manual, Cancelling, Installing }
    private State state;
    private bool checkedLaunch, permitted;
    internal bool Cancelling => state==State.Cancelling;

    internal bool CheckLaunch(string[] args,bool enabled)
    {
        if(checkedLaunch)return false;
        checkedLaunch=true;
        if(Program.SkipSavedKey(args) || args.Contains("--pair") || args.Contains("--maple-install") ||
            args.Contains("--update-receipt") || args.Contains("--update-reverted"))return false;
        permitted=enabled;
        return true;
    }

    internal bool Begin(bool automatic,bool enabled,string? available)
    {
        if(state!=State.Idle)return false;
        checkedLaunch=true;
        bool allowed=permitted;
        permitted=false;
        if(automatic && (!allowed || !enabled || string.IsNullOrEmpty(available)))return false;
        state=automatic ? State.Automatic : State.Manual;
        return true;
    }

    // Opting out also revokes a pending launch, without interrupting a
    // manual download. Neither operation can recall an installer handoff.
    internal bool Cancel(bool automaticOnly=false)
    {
        permitted=false;
        if(state!=State.Automatic && (automaticOnly || state!=State.Manual))return false;
        state=State.Cancelling;
        return true;
    }

    internal bool Install(bool stopping,bool enabled)
    {
        if(stopping || !(state==State.Manual || state==State.Automatic && enabled))return false;
        state=State.Installing;
        return true;
    }

    internal void Finish() => state=State.Idle;
}

public partial class Gallery
{
    private readonly PetUpdate.StartupNotice updateNotice = new();
    private readonly WindowsUpdateGate updateGate = new();
    private PetUpdate? updateJob;
    private bool quitAfterDownload;
    private bool UpdateStopping => closed || exiting || quitAfterDownload || Dispatcher.HasShutdownStarted;

    private static Version InstalledVersion()
    {
        var version = typeof(Gallery).Assembly.GetName().Version!;
        return new Version(version.Major, version.Minor, version.Build);
    }

    internal void CheckForUpdatesOnLaunch(string[] args)
    {
        if(UpdateStopping || !updateGate.CheckLaunch(args,group.Settings.AutoUpdate))return;
        _=updateNotice.CheckOnce(InstalledVersion(),() =>
        {
            if(UpdateStopping)return;
            RefreshUpdateBadge();
            StartUpdate(automatic:true);
        });
    }

    private void ToggleAutoUpdate()
    {
        bool enabled=SettingsPage.AutoUpdate.IsChecked==true;
        if(!enabled)CancelUpdate(automaticOnly:true);
        group.Settings.SetAutoUpdate(enabled);
        SettingsPage.AutoUpdate.IsChecked=group.Settings.AutoUpdate;
        UpdateCards();
    }

    private void RefreshUpdateBadge()
    {
        var next = updateNotice.Available;
        bool show = updateJob == null && !string.IsNullOrEmpty(next);
        UpdateDot.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetItemStatus(UpdateButton, show ? $"새 버전 {next} 사용 가능" : "");
        UpdateButton.ToolTip = updateJob != null ? "다운로드 취소" :
            show ? $"새 버전 {next} 설치 후 다시 시작합니다." : "새 버전이 있으면 설치 후 다시 시작합니다.";
    }

    private void UpdateStatus(string text)
    {
        UpdateNote.Text = text;
        UpdateNote.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void CancelUpdate(bool automaticOnly=false)
    {
        if(!updateGate.Cancel(automaticOnly))return;
        updateJob?.Cancel();
        UpdateButton.IsEnabled = false;
        UpdateLabel.Text = "취소 중";
    }

    private void UpdateClick(object sender, RoutedEventArgs e)
    {
        if (UpdateStopping || !UpdateButton.IsEnabled) return;
        if (updateJob!=null) CancelUpdate();
        else StartUpdate(automatic:false);
    }

    private async void StartUpdate(bool automatic)
    {
        if (UpdateStopping || !updateGate.Begin(automatic,group.Settings.AutoUpdate,updateNotice.Available)) return;
        updateNotice.Cancel();
        if (Environment.ProcessPath is not string exe ||
            Path.GetDirectoryName(exe) is not string parent ||
            WindowsInstall.InstalledFile(parent,exe)==null)
        {
            updateGate.Finish();
            UpdateStatus($"배포용 {PetUpdate.Product}에서 실행해 주세요.");
            return;
        }
        UpdateStatus("");
        var job = updateJob = new PetUpdate(InstalledVersion(), parent);
        RefreshUpdateBadge();
        while (!job.Completion.IsCompleted)
        {
            if (!updateGate.Cancelling) UpdateLabel.Text = job.Progress.Text + "  ×";
            await Task.WhenAny(job.Completion, Task.Delay(180));
        }
        var result = job.Progress;
        if (result.State == "ready")
        {
            if (updateGate.Install(UpdateStopping,group.Settings.AutoUpdate))
            {
                UpdateButton.IsEnabled = false;
                SettingsPage.AutoUpdate.IsEnabled = false;
                UpdateLabel.Text = "설치 준비 중";
                if (await Task.Run(() => WindowsInstall.Begin(exe, result)))
                {
                    updateJob = null;
                    ExitApp();
                    return;
                }
                SettingsPage.AutoUpdate.IsEnabled = true;
                UpdateStatus("설치 준비 실패");
            }
            PetUpdate.Discard(result.Stage);
        }
        else if (!updateGate.Cancelling && !UpdateStopping) UpdateStatus(result.Text);
        updateJob = null;
        updateGate.Finish();
        UpdateLabel.Text = "업데이트";
        updateNotice.Observe(result);
        RefreshUpdateBadge();
        UpdateButton.IsEnabled = true;
        if (quitAfterDownload) ExitApp();
    }

    internal void ReportLaunch(string[] args)
    {
        if (args.FirstOrDefault() == "--update-reverted") UpdateStatus("설치 실패 · 기존 버전 유지");
        if (args.Length >= 3 && args[0] == "--update-receipt" &&
            Guid.TryParseExact(args[1], "N", out var id) && int.TryParse(args[2], out int pid))
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (WindowsInstall.Acknowledge(id, pid)) UpdateStatus("업데이트 완료");
            });
        }
    }
}

// A copy of the running single-file app waits outside WPF. It can replace only
// the adjacent installed EXE, and only after the parent has released that EXE.
internal static class WindowsInstall
{
    private const string Worker = "Apply.exe";
    private const string Prefix = ".maple-pet-";
    private static string Signal(Guid id, string step) => $@"Local\MaplePet-{id:N}-{step}";

    // An upgrade delivered by an older installer keeps its original shortcut.
    // If both editions are present, replace only the running adjacent file.
    internal static string? InstalledFile(string directory, string? running)
    {
        if (string.IsNullOrEmpty(running)) return null;
        var leaf = Path.GetFileName(running);
        if (!string.Equals(leaf, PetUpdate.Product, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(leaf, PetUpdate.LegacyProduct, StringComparison.OrdinalIgnoreCase)) return null;
        var target = Path.Combine(directory, leaf);
        return string.Equals(target, running, StringComparison.OrdinalIgnoreCase) ? target : null;
    }

    private static string Hash(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }
    private static Process Start(string path, params string[] args)
    {
        var start = new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)! };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        return Process.Start(start) ?? throw new IOException();
    }

    public static bool Begin(string exe, PetUpdate.Status update)
    {
        try
        {
            var id = Guid.ParseExact(Path.GetFileName(update.Stage)[Prefix.Length..], "N");
            string copy = Path.Combine(update.Stage, Worker);
            string next = Path.Combine(update.Stage, PetUpdate.Product);
            File.Copy(exe, copy, false);
            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Signal(id,"worker"), out bool created);
            if (!created) return false;
            using var worker = Start(copy, "--maple-install", Environment.ProcessId.ToString(), id.ToString("N"),
                update.Version, Hash(next), Program.SampleArguments(Environment.GetCommandLineArgs()).Contains("--sample") ? "sample" : "normal",
                update.Legacy ? PetUpdate.LegacyTitle : PetUpdate.Title);
            return ready.WaitOne(TimeSpan.FromSeconds(12)) && !worker.HasExited;
        }
        catch (Exception) { return false; }
    }

    public static void Apply(string[] args)
    {
        if (args.Length != 7 || args[6] is not (PetUpdate.Title or PetUpdate.LegacyTitle) ||
            !int.TryParse(args[1], out int pid) || !Guid.TryParseExact(args[2],"N",out var id) ||
            !Version.TryParse(args[3],out var version) || Environment.ProcessPath is not string me ||
            Path.GetFileName(me) != Worker || Directory.GetParent(me) is not { Parent: { } folder } stage ||
            stage.Name != Prefix + id.ToString("N")) return;
        string? target = null;
        string next = Path.Combine(stage.FullName, PetUpdate.Product);
        string backup = Path.Combine(stage.FullName, "previous.exe");
        bool released = false, swapped = false;
        string[] options = args[5] == "sample" ? ["--sample", "--pair"] : [];
        try
        {
            using var parent = Process.GetProcessById(pid);
            target = InstalledFile(folder.FullName, parent.MainModule?.FileName);
            if (target == null ||
                stage.Attributes.HasFlag(FileAttributes.ReparsePoint) || Hash(me) != Hash(target) ||
                File.GetAttributes(next).HasFlag(FileAttributes.ReparsePoint)) return;
            var info = FileVersionInfo.GetVersionInfo(next);
            if (info.ProductName != args[6] || new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != version ||
                version <= typeof(WindowsInstall).Assembly.GetName().Version! || Hash(next) != args[4]) return;

            using var ready = EventWaitHandle.OpenExisting(Signal(id, "worker"));
            using var started = new EventWaitHandle(false, EventResetMode.ManualReset, Signal(id,"opened"), out bool created);
            if (!created) return;
            ready.Set();
            if (!parent.WaitForExit(30000)) return;
            released = true;
            if (Hash(next) != args[4] || Hash(me) != Hash(target)) throw new InvalidDataException();
            File.Replace(next, target, backup);
            swapped = true;
            using var child = Start(target, ["--update-receipt", id.ToString("N"), Environment.ProcessId.ToString(), .. options]);
            for (int i=0; i<300; i++)
            {
                if (started.WaitOne(100))
                {
                    try { File.Delete(backup); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    return;
                }
                if (child.HasExited) throw new IOException();
            }
            // Retain the backup if a slow startup has not reported yet.
        }
        catch (Exception)
        {
            try
            {
                if (!released || target == null) return;
                if (swapped) File.Replace(backup, target, null);
                else if (!File.Exists(target) && File.Exists(backup)) File.Move(backup, target);
                using var restored = Start(target, ["--update-reverted", .. options]);
            }
            catch (Exception) { MessageBox.Show("자동 복구에 실패했습니다. 설치 폴더를 확인해 주세요.", PetUpdate.Title); }
        }
    }

    public static bool Acknowledge(Guid id, int pid)
    {
        try
        {
            if (Environment.ProcessPath is not string path) return false;
            string stage = Path.Combine(Path.GetDirectoryName(path)!, Prefix + id.ToString("N"));
            string copy = Path.Combine(stage, Worker);
            using var worker = Process.GetProcessById(pid);
            if (!string.Equals(worker.MainModule?.FileName, copy, StringComparison.OrdinalIgnoreCase)) return false;
            using var signal = EventWaitHandle.OpenExisting(Signal(id,"opened"));
            // Keep a process handle across the signal, even if the worker exits immediately.
            var process = Process.GetProcessById(pid);
            signal.Set();
            _ = Task.Run(() =>
            {
                try
                {
                    using (process) { if (!process.WaitForExit(10000)) return; }
                    if (File.GetAttributes(stage).HasFlag(FileAttributes.ReparsePoint)) return;
                    File.Delete(copy);
                    Directory.Delete(stage);
                }
                catch (Exception) { /* A retained backup must not be deleted. */ }
            });
            return true;
        }
        catch (Exception) { return false; }
    }
}
