using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private sealed class OfflineList : HttpMessageHandler
    {
        public int Calls;
        public string Expected = "";
        public bool Matched = true;
        public HttpStatusCode Status = HttpStatusCode.OK;
        public string? Body;
        public bool Throw;
        public TaskCompletionSource<HttpResponseMessage>? Hold;
        public CancellationToken Token;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Token = ct;
            Calls++;
            Matched &= request.RequestUri?.PathAndQuery == "/maplestory/v1/character/list" &&
                request.Headers.TryGetValues("x-nxopen-api-key",out var values) &&
                values.SequenceEqual(new[] {Expected});
            if (Throw) throw new IOException("deliberate offline fixture");
            if (Hold != null) return Hold.Task; // deliberately uncooperative
            return Task.FromResult(Status == HttpStatusCode.OK ? Json(Body ?? RosterFixture()) : new HttpResponseMessage(Status));
        }
    }

    private static async Task CheckKeys()
    {
        int initial=passed;
        var root=Directory.CreateTempSubdirectory("avatar-key-test-");
        string path=Path.Combine(root.FullName,"sample.bin");
        string input=Path.Combine(root.FullName,"picked.txt");
        string settings=Path.Combine(root.FullName,"settings.json");
        string first="sample-"+Guid.NewGuid().ToString("N");
        string second="sample-"+Guid.NewGuid().ToString("N");
        var store=new SavedKey(path);
        bool Same(string expected) => new SavedKey(path).Read(true,out var key).Ready && key==expected;
        ConnectionPanel Dialog(OfflineList http) => new(null,new Nexon(http),saved:new SavedKey(path),settings:new Preferences(settings));
        static bool Contains(byte[] bytes,string value) =>
            bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(value))>=0 || bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(value))>=0;
        try
        {
            Check(store.Inspect().State==KeyState.Missing && ConnectionStart.Decide([],store)==default &&
                ConnectionStart.Decide(["--connect"],store)==new ConnectionStart(true,false),
                "no enrollment means no automatic request");
            var h=new OfflineList { Expected=first };
            var ui=Dialog(h);
            try
            {
                Check(!ui.IsVisible && PresentationSource.FromVisual(ui)==null && ui.Remember.IsChecked==true &&
                    ui.SavedPanel.Visibility==Visibility.Collapsed && !File.Exists(path) && h.Calls==0,
                    "new profile preselects saving without creating or fetching credentials");
                ui.Remember.IsChecked=false;
                ui.Remember.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                ui.Close();
                h=new OfflineList { Expected=first };
                ui=Dialog(h);
                Check(ui.Remember.IsChecked==false,"unchecked first connection stays unchecked after reopening");
                ui.Secret.Password=first;
                await ui.LookupAsync();
                Check(h.Calls==1 && h.Matched && ui.Roster?.Members.Length==10 && ui.Secret.Password.Length==0 &&
                    !File.Exists(path),"unchecked lookup never writes a key");
                ui.ReturnToEntry();
                ui.Remember.IsChecked=true;
                ui.Secret.Password="invalid key";
                await ui.LookupAsync();
                Check(h.Calls==1 && !File.Exists(path),"invalid input never reaches storage or transport");
                foreach(var code in new[] { HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized,
                    HttpStatusCode.ServiceUnavailable,HttpStatusCode.TooManyRequests })
                {
                    h.Status=code;
                    ui.Secret.Password=first;
                    await ui.LookupAsync();
                    Check(!File.Exists(path) && ui.Roster==null && ui.Secret.IsEnabled && !ui.Status.Text.Contains(first),
                        $"no enrollment after failed list {(int)code}");
                }
                h.Status=HttpStatusCode.OK;
                h.Body="{}";
                await ui.LookupAsync();
                Check(ui.Roster==null && !File.Exists(path),"malformed success does not enroll");
                h.Body="{\"account_list\":[]}";
                await ui.LookupAsync();
                Check(ui.Roster==null && !File.Exists(path),"empty success does not enroll");
                h.Body=null;
                await ui.LookupAsync();
                Check(Same(first) && store.Inspect().State==KeyState.Automatic &&
                    ui.Roster?.Members.Length==10 && ui.Secret.Password.Length==0 && ui.InvalidatePrevious,
                    "verified manual opt-in round trips through Windows current-user DPAPI");
                var bytes=File.ReadAllBytes(path);
                Check(!Contains(bytes,first) && !Contains(bytes,"character_list") && !Contains(bytes,"겨울바람") &&
                    root.GetFiles().All(f=>f.Name is "settings.json" or "sample.bin"),"only preferences and protected blob remain after atomic save");
                byte[] opened=ProtectedData.Unprotect(bytes,"MapleAvatar/Nexon/CurrentUser/v1"u8.ToArray(),DataProtectionScope.CurrentUser);
                try
                {
                    Check(opened.Length==2+first.Length && opened[0]==1 && opened[1]==1 &&
                        opened.AsSpan(2).SequenceEqual(Encoding.ASCII.GetBytes(first)),
                        "protected payload contains only format, toggle and credential");
                }
                finally { CryptographicOperations.ZeroMemory(opened); }
                ui.Members.SelectedItems.Add(ui.Roster!.Members[0]);
                var config=new Preferences(settings);
                config.Speed(config.Identity(ui.SelectedPets().Single()),115);
                config.Save();
                var json=File.ReadAllBytes(settings);
                Check(!Contains(json,first) && !Contains(json,"겨울바람") && !Contains(json,"character_list") &&
                    !Contains(json,"nexon-key"),"profile persistence stays independent of credentials");
            }
            finally { ui.Close(); }

            byte[] before=File.ReadAllBytes(path);
            Check(ConnectionStart.Decide([],new SavedKey(path))==new ConnectionStart(true,true) &&
                ConnectionStart.Decide(["--connect","--walk"],store)==new ConnectionStart(true,true) &&
                new[] {"--walk","--sample","--pair","--verify","--sample-check"}.All(a=>ConnectionStart.Decide([a],store)==default),
                "normal restart opens picker once, explicit sample and verification routes stay offline");
            h=new OfflineList { Expected=first };
            ui=Dialog(h);
            try
            {
                Check(ui.Remember.IsChecked==false,"stored key replacement is never preselected");
                await ui.TryAutomaticAsync();
                await ui.TryAutomaticAsync();
                Check(h.Matched && h.Calls==1 && ui.Members.Items.Count==10 && ui.Members.SelectedItems.Count==0 &&
                    ui.Secret.Password.Length==0 && ui.Remember.IsChecked==false &&
                    before.SequenceEqual(File.ReadAllBytes(path)),"automatic lookup in fresh dialog never preselects, echoes or rewrites key");
                ui.ToggleAutomatic();
                Check(Same(first) && store.Inspect().State==KeyState.Manual && !ConnectionStart.Decide([],store).Open &&
                    ui.Roster!=null,"disable automatic lookup independently while retaining protected key");
            }
            finally { ui.Close(); }
            h=new OfflineList { Expected=first };
            ui=Dialog(h);
            try
            {
                await ui.TryAutomaticAsync();
                Check(h.Calls==0 && ui.UseSaved.Visibility==Visibility.Visible,"disabled startup never sends a request");
                await ui.SavedLookupAsync();
                Check(h.Calls==1 && h.Matched && ui.Roster!=null && store.Inspect().State==KeyState.Manual,
                    "manual reuse does not re-enable automatic lookup");
                ui.ToggleAutomatic();
                Check(ConnectionStart.Decide([],store).Automatic && Same(first),"explicit re-enable retains credential");
            }
            finally { ui.Close(); }

            h=new OfflineList { Expected=first, Throw=true };
            ui=Dialog(h);
            try
            {
                before=File.ReadAllBytes(path);
                await ui.TryAutomaticAsync();
                await ui.TryAutomaticAsync();
                Check(h.Calls==1 && h.Matched && ui.Secret.IsEnabled && ui.Status.Visibility==Visibility.Visible &&
                    !ui.Status.Text.Contains(first) && before.SequenceEqual(File.ReadAllBytes(path)),
                    "automatic network failure is one-shot and recoverable");
                h.Throw=false;
                h.Expected=second;
                h.Status=HttpStatusCode.Forbidden;
                ui.Secret.Password=second;
                ui.Remember.IsChecked=true;
                await ui.LookupAsync();
                Check(ui.Roster==null && h.Matched && before.SequenceEqual(File.ReadAllBytes(path)),
                    "invalid replacement preserves previous ciphertext exactly");
                h.Status=HttpStatusCode.OK;
                ui.Remember.IsChecked=false;
                await ui.LookupAsync();
                Check(ui.Roster!=null && Same(first) && before.SequenceEqual(File.ReadAllBytes(path)),
                    "successful session-only switch leaves remembered account intact");
                ui.ReturnToEntry();
                ui.Remember.IsChecked=true;
                ui.AcceptFile(null);
                Check(ui.Secret.Password.Length==0 && Same(first),"cancel file chooser makes no changes");
                ui.AcceptFile(Path.Combine(root.FullName,"absent.txt"));
                Check(ui.Secret.Password.Length==0 && ui.Status.Visibility==Visibility.Visible && Same(first),
                    "file read failure preserves old credential");
                File.WriteAllText(input,second+"\r\n");
                var original=File.ReadAllBytes(input);
                ui.AcceptFile(input);
                Check(ui.Secret.Password==second && Same(first),"choosing an existing fixture file alone never enrolls it");
                await ui.LookupAsync();
                Check(Same(second) && ui.Roster!=null && !Contains(File.ReadAllBytes(path),second) &&
                    original.SequenceEqual(File.ReadAllBytes(input)),"verified file import replaces credential without editing input");
                var layout=(FrameworkElement)ui.Content;
                layout.Measure(new Size(568,590));
                layout.Arrange(new Rect(0,0,568,590));
                layout.UpdateLayout();
                Check(!ui.IsVisible && PresentationSource.FromVisual(layout)==null &&
                    ui.Members.ActualHeight>120 && ui.Forget.ActualWidth>50 && ui.ToggleAuto.ActualWidth>60 &&
                    ui.Confirm.ActualWidth>60 && ui.SavedPanel.ActualWidth<560,
                    "picker list and stored-key actions fit a short layout without a real window");
            }
            finally { ui.Close(); }
            h=new OfflineList { Expected=first };
            ui=Dialog(h);
            try
            {
                before=File.ReadAllBytes(path);
                ui.Secret.Password=first;
                ui.Remember.IsChecked=true;
                using(var blocked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                    await ui.LookupAsync();
                Check(ui.Roster!=null && ui.Status.Visibility==Visibility.Visible &&
                    !ui.Status.Text.Contains(first) && before.SequenceEqual(File.ReadAllBytes(path)) &&
                    !root.GetFiles().Any(f=>f.Extension is ".tmp" or ".lock"),
                    "denied replacement keeps old file, clears staging and still allows character selection");
                using(var blocked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                    ui.DeleteSaved();
                Check(Same(second) && ui.Status.Text.Contains("삭제하지") && ui.SavedPanel.Visibility==Visibility.Visible,
                    "delete failure remains visible and recoverable");
            }
            finally { ui.Close(); }

            h=new OfflineList { Expected=first,Hold=new(TaskCreationOptions.RunContinuationsAsynchronously) };
            ui=Dialog(h);
            try
            {
                ui.Secret.Password=first;
                ui.Remember.IsChecked=true;
                var pending=ui.LookupAsync();
                await ui.LookupAsync();
                Check(h.Calls==1 && !ui.Remember.IsEnabled,"busy request cannot duplicate or change enrollment");
                ui.CancelLookup();
                h.Hold.SetResult(Json(RosterFixture()));
                await pending;
                Check(h.Token.IsCancellationRequested && ui.Roster==null && ui.Secret.IsEnabled && Same(second),
                    "cancel pending change before a delayed successful response");
            }
            finally { ui.Close(); }

            h=new OfflineList { Expected=second,Hold=new(TaskCreationOptions.RunContinuationsAsynchronously) };
            ui=Dialog(h);
            try
            {
                var pending=ui.TryAutomaticAsync();
                ui.ToggleAutomatic();
                h.Hold.SetResult(Json(RosterFixture()));
                await pending;
                Check(ui.Roster==null && Same(second) && !ConnectionStart.Decide([],store).Open &&
                    h.Token.IsCancellationRequested,"disable automatic lookup in flight suppresses late roster");
                ui.ToggleAutomatic();
            }
            finally { ui.Close(); }

            h=new OfflineList { Expected=first,Hold=new(TaskCreationOptions.RunContinuationsAsynchronously) };
            ui=Dialog(h);
            try
            {
                ui.Remember.IsChecked=true;
                ui.Secret.Password=first;
                var pending=ui.LookupAsync();
                ui.DeleteSaved();
                h.Hold.SetResult(Json(RosterFixture()));
                await pending;
                await ui.TryAutomaticAsync();
                Check(!File.Exists(path) && h.Token.IsCancellationRequested && ui.Secret.Password.Length==0 &&
                    ui.Roster==null && ui.InvalidatePrevious && !ConnectionStart.Decide([],store).Open &&
                    ui.SavedPanel.Visibility==Visibility.Collapsed && h.Calls==1,
                    "delete cancels pending replacement and never resurrects deleted key");
                Check(File.ReadAllText(input)==second+"\r\n","forget never deletes original text file");
            }
            finally { ui.Close(); }

            h=new OfflineList { Expected=first,Hold=new(TaskCreationOptions.RunContinuationsAsynchronously) };
            ui=Dialog(h);
            ui.Remember.IsChecked=true;
            ui.Secret.Password=first;
            var closing=ui.LookupAsync();
            ui.Close();
            h.Hold.SetResult(Json(RosterFixture()));
            await closing;
            Check(h.Token.IsCancellationRequested && !File.Exists(path) && ui.Roster==null && ui.Secret.Password.Length==0,
                "closed dialog discards uncooperative response");

            File.WriteAllBytes(path,[1,2,3,4]);
            h=new OfflineList { Expected=first };
            ui=Dialog(h);
            try
            {
                await ui.TryAutomaticAsync();
                Check(store.Inspect().State==KeyState.Damaged && ConnectionStart.Decide([],store)==new ConnectionStart(true,false)
                    && ui.Forget.Visibility==Visibility.Visible && ui.UseSaved.Visibility==Visibility.Collapsed &&
                    ui.Secret.IsEnabled && ui.Remember.IsChecked==false && h.Calls==0,"damaged DPAPI blob opens manual recovery without sending data");
                ui.Secret.Password=first;
                ui.Remember.IsChecked=true;
                await ui.LookupAsync();
                Check(Same(first) && ui.Roster!=null,"verified opt-in replaces a damaged blob");
            }
            finally { ui.Close(); }
            h=new OfflineList {Expected=second,Hold=new(TaskCreationOptions.RunContinuationsAsynchronously)};
            ui=Dialog(h);
            try
            {
                ui.Secret.Password=second;
                ui.Remember.IsChecked=true;
                var pending=ui.LookupAsync();
                Check(new SavedKey(path).Forget(store.Inspect()),"independent instance forgets old credential");
                h.Hold.SetResult(Json(RosterFixture()));
                await pending;
                Check(!File.Exists(path) && ui.Roster!=null && ui.Status.Text.Contains("저장하지"),
                    "compare previous blob before writing after another instance deletes it");
            }
            finally { ui.Close(); }
            h=new OfflineList {Expected=first};
            ui=Dialog(h);
            try
            {
                ui.Secret.Password=first;
                ui.Remember.IsChecked=true;
                await ui.LookupAsync();
            }
            finally { ui.Close(); }
            h=new OfflineList {Expected=first,Hold=new(TaskCreationOptions.RunContinuationsAsynchronously)};
            ui=Dialog(h);
            try
            {
                var old=ui.TryAutomaticAsync();
                var delay=h.Hold;
                ui.DeleteSaved();
                h.Hold=null;
                h.Expected=second;
                ui.Secret.Password=second;
                await ui.LookupAsync();
                delay.SetResult(Json(RosterFixture()));
                await old;
                await ui.TryAutomaticAsync();
                Check(h.Calls==2 && h.Matched && ui.Roster!=null &&
                    ui.Roster.Choose(ui.Roster.Members[0]).Key==second && !File.Exists(path),
                    "late automatic result cannot replace a newer session after forget");
            }
            finally { ui.Close(); }
            File.WriteAllBytes(path,new byte[8193]);
            Check(store.Inspect().State==KeyState.Damaged && store.Forget(store.Inspect()) && !File.Exists(path),
                "oversized damaged file can be removed without decoding it");
            var failPath=Path.Combine(input,"unwritable.bin");
            h=new OfflineList{Expected=first};
            ui=new ConnectionPanel(null,new Nexon(h),saved:new SavedKey(failPath));
            try
            {
                ui.Secret.Password=first;
                ui.Remember.IsChecked=true;
                await ui.LookupAsync();
                Check(ui.Roster!=null && !File.Exists(failPath) && File.ReadAllText(input)==second+"\r\n" &&
                    (ui.Status.Visibility==Visibility.Visible || ui.SavedPanel.Visibility==Visibility.Visible),
                    "unusable location permits session-only recovery and preserves external file");
            }
            finally { ui.Close(); }
            Check(root.GetFiles().All(f=>f.Name is "picked.txt" or "settings.json"),"no remaining staging, lock or key files");
        }
        finally
        {
            foreach(var f in new[] {input,settings,path}) File.Delete(f);
            root.Delete();
        }
        Console.WriteLine($"KEYS  {passed-initial} checks");
    }
}
