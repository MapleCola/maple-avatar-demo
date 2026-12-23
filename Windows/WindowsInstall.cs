using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

public partial class Gallery
{
    private readonly PetUpdate.StartupNotice updateNotice = new();
    private PetUpdate? updateJob;
    private bool quitAfterDownload;

    private static Version InstalledVersion()
    {
        var version = typeof(Gallery).Assembly.GetName().Version!;
        return new Version(version.Major, version.Minor, version.Build);
    }

    internal void CheckForUpdatesOnLaunch() => _ = updateNotice.CheckOnce(InstalledVersion(), RefreshUpdateBadge);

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

    private async void UpdateClick(object sender, RoutedEventArgs e)
    {
        if (closed || exiting) return;
        if (updateJob is { } pending)
        {
            pending.Cancel();
            UpdateButton.IsEnabled = false;
            UpdateLabel.Text = "취소 중";
            return;
        }

        if (Environment.ProcessPath is not string exe ||
            !string.Equals(Path.GetFileName(exe), PetUpdate.Product, StringComparison.OrdinalIgnoreCase) ||
            Path.GetDirectoryName(exe) is not string parent)
        {
            UpdateStatus("배포용 메이플 펫.exe에서 실행해 주세요.");
            return;
        }
        UpdateStatus("");
        updateNotice.Cancel();
        var job = updateJob = new PetUpdate(InstalledVersion(), parent);
        RefreshUpdateBadge();
        while (!job.Completion.IsCompleted)
        {
            if (UpdateButton.IsEnabled) UpdateLabel.Text = job.Progress.Text + "  ×";
            await Task.WhenAny(job.Completion, Task.Delay(180));
        }
        var result = job.Progress;
        bool cancelled = !UpdateButton.IsEnabled || quitAfterDownload || closed || exiting;
        if (result.State == "ready")
        {
            if (!cancelled)
            {
                UpdateButton.IsEnabled = false;
                UpdateLabel.Text = "설치 준비 중";
                if (await Task.Run(() => WindowsInstall.Begin(exe, result)))
                {
                    updateJob = null;
                    ExitApp();
                    return;
                }
                UpdateStatus("설치 준비 실패");
            }
            PetUpdate.Discard(result.Stage);
        }
        else if (!cancelled) UpdateStatus(result.Text);
        updateJob = null;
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
                update.Version, Hash(next), Environment.GetCommandLineArgs().Contains("--sample") ? "sample" : "normal");
            return ready.WaitOne(TimeSpan.FromSeconds(12)) && !worker.HasExited;
        }
        catch (Exception) { return false; }
    }

    public static void Apply(string[] args)
    {
        if (args.Length != 6 || !int.TryParse(args[1], out int pid) || !Guid.TryParseExact(args[2],"N",out var id) ||
            !Version.TryParse(args[3],out var version) || Environment.ProcessPath is not string me ||
            Path.GetFileName(me) != Worker || Directory.GetParent(me) is not { Parent: { } folder } stage ||
            stage.Name != Prefix + id.ToString("N")) return;
        string target = Path.Combine(folder.FullName, PetUpdate.Product);
        string next = Path.Combine(stage.FullName, PetUpdate.Product);
        string backup = Path.Combine(stage.FullName, "previous.exe");
        bool released = false, swapped = false;
        string[] options = args[5] == "sample" ? ["--sample", "--pair"] : [];
        try
        {
            using var parent = Process.GetProcessById(pid);
            if (!string.Equals(parent.MainModule?.FileName, target, StringComparison.OrdinalIgnoreCase) ||
                stage.Attributes.HasFlag(FileAttributes.ReparsePoint) || Hash(me) != Hash(target) ||
                File.GetAttributes(next).HasFlag(FileAttributes.ReparsePoint)) return;
            var info = FileVersionInfo.GetVersionInfo(next);
            if (info.ProductName != "메이플 펫" || new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != version ||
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
                if (!released) return;
                if (swapped) File.Replace(backup, target, null);
                else if (!File.Exists(target) && File.Exists(backup)) File.Move(backup, target);
                using var restored = Start(target, ["--update-reverted", .. options]);
            }
            catch (Exception) { MessageBox.Show("자동 복구에 실패했습니다. 설치 폴더를 확인해 주세요.", "메이플 펫"); }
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
