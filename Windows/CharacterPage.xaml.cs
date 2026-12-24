using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Avatar;

public partial class CharacterPage : UserControl
{
    internal PetSession? Pet { get; private set; }

    public CharacterPage()
    {
        InitializeComponent();
        // IsVisible follows both ancestor tabs and the main window. Hidden pages
        // must not start new artwork or scheduler requests, even during startup.
        IsVisibleChanged += (_, _) => Pet?.Detail(IsVisible);
    }

    internal void Bind(PetSession pet)
    {
        if (Pet == pet) return;
        Unbind();
        Pet = pet;
        NameText.Text = pet.Spec.Name;
        AutomationProperties.SetName(Portrait, pet.Spec.Name + " 외형");
        PortraitBox.Background = (System.Windows.Media.Brush)PortraitBox.FindResource(pet.Lane == 0 ? "MintPortrait" : "VioletPortrait");
        var character = pet.Spec.Character;
        if (character == null) CharacterInfo.Text = "오프라인 샘플   ·   모의 진행도";
        else
        {
            var world = string.IsNullOrWhiteSpace(character.World) ? "월드 미확인" : character.World;
            var job = string.IsNullOrWhiteSpace(character.Job) ? "직업 미확인" : character.Job;
            var level = character.Level > 0 ? $"Lv. {character.Level}" : "레벨 미확인";
            CharacterInfo.Text = $"{world}   ·   {job}   ·   {level}";
        }
        CopyName.Visibility = character == null ? Visibility.Collapsed : Visibility.Visible;
        Feedback.Visibility = Visibility.Collapsed;
        Schedule.Bind(pet, compact: false);
        if (IsVisible) pet.Detail(true);
        RefreshImage();
        Scroller.ScrollToTop();
    }

    internal void RefreshImage()
    {
        if (Pet == null) return;
        var activity = Pet.Walking ? "산책 중" : Pet.WantsWalk ? "준비 중" : "산책 중지";
        Temperament.Text = $"{activity}   ·   {SocialText.Traits[(int)Pet.Actor.Trait]}";
        var frame = Pet.Portrait;
        if (frame != null)
        {
            var ink = frame.Bounds;
            Portrait.Show(frame, new Rect(ink.X, ink.Y, ink.Width, ink.Height));
            Missing.Text = "";
        }
        else
        {
            Portrait.Show(null, Rect.Empty);
            Missing.Text = Pet.Loading ? "불러오는 중" : "외형 없음";
        }
    }

    internal void Unbind()
    {
        if (Pet == null) return;
        var previous = Pet;
        Pet = null;
        Schedule.Unbind();
        Portrait.Show(null, Rect.Empty);
        NameText.Text = CharacterInfo.Text = Temperament.Text = Missing.Text = Feedback.Text = "";
        AutomationProperties.SetName(Portrait, "");
        previous.Detail(false);
    }

    private void Notify(string message)
    {
        Feedback.Text = message;
        Feedback.Visibility = Visibility.Visible;
    }

    private void CopyClick(object sender, RoutedEventArgs e)
    {
        if (Pet?.Spec.Character is not { } character) return;
        try
        {
            Clipboard.SetText(character.Name);
            Notify("닉네임을 복사했어요.");
        }
        catch (Exception error) when (error is ExternalException or InvalidOperationException)
        {
            Notify("복사하지 못했어요. 잠시 후 다시 시도해 주세요.");
        }
    }

    private void ScouterClick(object sender, RoutedEventArgs e)
    {
        // An external site never receives the character, account ID or key.
        try
        {
            using var browser = Process.Start(new ProcessStartInfo("https://maplescouter.com/") { UseShellExecute = true });
            Feedback.Visibility = Visibility.Collapsed;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            Notify("브라우저를 열지 못했어요. maplescouter.com");
        }
    }
}
