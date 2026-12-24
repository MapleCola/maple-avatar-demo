using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckWindowRuleView()
    {
        var temp=Directory.CreateTempSubdirectory("window-rule-view-");
        var file=Path.Combine(temp.FullName,"settings.json");
        // Exercise the WPF controls without enumerating any desktop windows.
        static WindowRuleDialog Open(WindowRules rules)=>new(rules,static ()=>[
            new WindowChoice(30,"long-name.exe","아주 긴 이름이 표시되는 앱의 두 번째 작업 창",-1920,10,1400,980,false),
            new WindowChoice(31,"maplestory.exe","메이플스토리",15,40,1000,720,true)]);
        static bool Fits(WindowRuleDialog view,double width,double height)
        {
            // Reserve space for non-client borders and title bar. The content
            // never needs a live HWND or a desktop screenshot to lay out.
            var area=new Size(width-20,height-44);
            var root=(FrameworkElement)view.Content;
            root.Measure(area);
            root.Arrange(new Rect(area));
            root.UpdateLayout();
            bool FitsNote(TextBlock note)=>note.TextWrapping==TextWrapping.Wrap &&
                note.ActualWidth>0 && note.ActualHeight>=note.FontSize &&
                note.ActualHeight+1>=note.DesiredSize.Height && note.ActualWidth<=root.ActualWidth+1;
            return FitsNote(view.Coverage) && FitsNote(view.Ordinary) && FitsNote(view.Scope) &&
                view.Tabs.ActualHeight>=52 && view.Maple.ActualWidth<=root.ActualWidth;
        }
        static void Set(CheckBox box,bool value)
        {
            box.IsChecked=value;
            box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        try
        {
            File.WriteAllText(file,"""{"BlockMaple":false,"Apps":{"sample.exe":"Sample.exe"}}""");
            var rules=WindowRules.Load(file);
            var view=Open(rules);
            try
            {
                Check(view.BehindWithoutExit.IsChecked==true && view.Maple.IsChecked==false &&
                    view.Exclusions.Items.Count==1,"old files show the new default and keep existing exclusions");
                Check(Fits(view,648,568) && Fits(view,view.MinWidth,view.MinHeight),
                    "coverage notes wrap at the default and minimum dialog sizes without hiding the list");
                var help=AutomationProperties.GetHelpText(view.BehindWithoutExit);
                Check(help.Contains("최대화") && help.Contains("직접 제외") &&
                    AutomationProperties.GetHelpText(view.Maple).Contains("꺼도") &&
                    view.Coverage.Text.Contains("뒤로만") && view.Ordinary.Text.Contains("일반 창"),
                    "visible notes and checkbox hints distinguish permanent coverage from ordinary windows");
                Set(view.BehindWithoutExit,false);
                Check(!rules.BehindWithoutExit && !rules.BlockMaple && rules.Warning.Length==0 &&
                    view.Exclusions.Items.Count==1 && WindowExclusions.BlocksApp("sample.exe"),
                    "ordinary window checkbox updates independently and keeps the app excluded");
            }
            finally {view.Close();}
            var restored=Open(WindowRules.Load(file));
            try
            {
                Check(restored.BehindWithoutExit.IsChecked==false && restored.Maple.IsChecked==false &&
                    restored.Exclusions.Items.Count==1,"the unchecked option persists after reopening");
                Set(restored.BehindWithoutExit,true);
                Check(WindowRules.Load(file).BehindWithoutExit,"checking the option again persists");
            }
            finally {restored.Close();}
        }
        finally
        {
            WindowExclusions.Apply(true,[],[]);
            temp.Delete(true);
        }
    }
}
