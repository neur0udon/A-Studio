using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using System.Globalization;
using System.Text.Json;

namespace AStudio;

internal sealed partial class DesktopWindow
{
    readonly Button volumeButton81 = new()
    {
        Content = new PathIcon
        {
            Width = 19, Height = 17,
            Data = Geometry.Parse("M1,8 L5,8 L11,3 L11,21 L5,16 L1,16 Z " +
                "M14,7 C18,9 18,15 14,17 L13,15 C16,13.5 16,10.5 13,9 Z " +
                "M17,3 C24,7 24,17 17,21 L16,19 C21.5,15.5 21.5,8.5 16,5 Z")
        },
        Width = 34, Height = 28, MinHeight = 26, Focusable = false,
        Foreground = Text, Background = ButtonBlue, BorderThickness = new Thickness(0),
        Padding = new Thickness(3), CornerRadius = new CornerRadius(5),
        VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center
    };
    readonly Border volumePanel81 = new()
    {
        IsVisible = false, Width = 246, ZIndex = 40,
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
        Background = PanelBlue, BorderBrush = Brush("#496079"), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10), Padding = new Thickness(15, 12), Margin = new Thickness(0, 0, 14, 9)
    };
    readonly TextBox bgmInput81 = NumberField(94), hitInput81 = NumberField(94);
    readonly TextBlock volumeHint81 = Label("", 12, Soft);
    bool volumeDirty81;
    string? volumeNotice81;
    bool VolumeEditing81 => volumePanel81.IsVisible && volumePanel81.IsKeyboardFocusWithin;
    Control VolumeButton81() => volumeButton81;

    static bool ParseVolume81(string? raw, out double value) =>
        double.TryParse(raw?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
        && value is >= 0 and <= 1;

    static string ShowVolume81(double value) => value.ToString("0.###############", CultureInfo.InvariantCulture);

    // Keep the audio engine and preference file in linear master gains. The
    // panel has separate scales so quiet backing tracks are easy to adjust.
    internal static double PanelGain92(bool music, double dial)
    {
        if (dial <= 0 || dial >= 1) return Math.Clamp(dial, 0, 1);
        if (!music)
        {
            // .5 on the panel gives .8 of the old single-note level, including
            // the extra loudness of the new pulse. The upper half reaches 1.25.
            const double oldSingleAtMidpoint = .8;
            double bend = 4 * (oldSingleAtMidpoint / DeskAudio.ChordGain(1) - .5);
            return dial * (1 + bend * (1 - dial));
        }
        // Linear below .5, then smooth acceleration. .5 -> .15, .6 -> .2.
        double high = Math.Max(0, dial - .5);
        return .3 * dial + high * high * (1.8 + 2 * high);
    }
    internal static double PanelDial92(bool music, double gain)
    {
        if (gain <= 0 || gain >= 1) return Math.Clamp(gain, 0, 1);
        double low = 0, high = 1;
        for (int i = 0; i < 48; ++i)
        {
            double mid = (low + high) * .5;
            if (PanelGain92(music, mid) < gain) low = mid;
            else high = mid;
        }
        return Math.Round((low + high) * .5, 12);
    }
    double CurrentDial92(bool music)
    {
        var state = audio.Volumes81;
        return PanelDial92(music, music ? state.Bgm : state.Hit);
    }

    void AddVolume81(Grid view)
    {
        try
        {
            var (bgm, hit) = prefs.LoadVolumes81();
            audio.SetVolumes81(bgm, hit);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            audio.SetVolumes81(DeskPrefs.DefaultBgm92, 1);
            volumeNotice81 = "设置读取失败，已用默认音量";
        }

        var panel = new StackPanel { Spacing = 8 };
        var title = Label("音量", 16);
        title.FontWeight = FontWeight.SemiBold;
        panel.Children.Add(FillRow108("*,Auto", title, Label("0 静音  ·  1 最大", 12, Soft)));
        void AddField(TextBox box, string name, bool music)
        {
            double Current() => CurrentDial92(music);
            box.Text = ShowVolume81(Current());
            box.MaxLength = 15;
            box.Watermark = "0.5";
            ToolTip.SetTip(box, music ? "0.5 对应旧版 BGM 的 0.15，0.6 对应 0.2。" :
                "0.5 对应旧版单键的 0.8，1 对应 1.25。同一拍点的音符越多，按键音越强。");
            AutomationProperties.SetName(box, name + "音量，0 到 1");
            var percent = Label("", 12, Soft);
            percent.TextAlignment = TextAlignment.Right;
            void Reflect() => percent.Text = (Current() * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%";
            Reflect();
            panel.Children.Add(FillRow108("*,Auto,56", Label(name, 14), box, percent));
            box.GotFocus += (_, _) => box.SelectAll();
            box.PropertyChanged += (_, e) =>
            {
                if (e.Property != TextBox.TextProperty || !volumePanel81.IsVisible) return;
                if (ParseVolume81(box.Text, out var level) && level != Current())
                {
                    var (bgm, hit) = audio.Volumes81;
                    if (music) bgm = PanelGain92(true, level);
                    else hit = PanelGain92(false, level);
                    audio.SetVolumes81(bgm, hit);
                    volumeDirty81 = true;
                    Reflect();
                }
                HintVolume81();
            };
            box.LostFocus += (_, _) =>
            {
                if (!volumePanel81.IsVisible) return;
                box.Text = ShowVolume81(Current());
                SaveVolume81();
            };
        }
        AddField(bgmInput81, "BGM", true);
        AddField(hitInput81, "按键音", false);
        panel.Children.Add(volumeHint81);
        volumePanel81.Child = panel;
        Grid.SetRow(volumePanel81, 3);
        view.Children.Add(volumePanel81);
        KeyboardNavigation.SetTabNavigation(volumePanel81, KeyboardNavigationMode.Cycle);
        AutomationProperties.SetName(volumeButton81, "音量");
        ToolTip.SetTip(volumeButton81, "调节 BGM 和按键音音量");
        volumeButton81.Click += (_, _) =>
        {
            if (closed || modal || RoadCaptured || overview.Dragging || canvas.WheelEngaged) return;
            if (volumePanel81.IsVisible) { CloseVolume81(); return; }
            volumePanel81.IsVisible = true;
            volumeButton81.Background = Mint;
            volumeButton81.Foreground = Ink;
            HintVolume81();
            bgmInput81.Focus();
        };
        volumePanel81.AddHandler(KeyDownEvent, (sender, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape) || keys.Composing) return;
            e.Handled = true;
            if (e.Key == Key.Enter && e.Source is TextBox field && !ParseVolume81(field.Text, out _))
            {
                field.SelectAll();
                return;
            }
            CloseVolume81();
        }, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!volumePanel81.IsVisible || e.Source is not Visual source ||
                source == volumeButton81 || volumeButton81.IsVisualAncestorOf(source) ||
                source == volumePanel81 || volumePanel81.IsVisualAncestorOf(source)) return;
            CloseVolume81();
        }, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => CloseVolume81();
        Closing += (_, _) => SaveVolume81();
    }

    void HintVolume81()
    {
        bool valid = ParseVolume81(bgmInput81.Text, out _) && ParseVolume81(hitInput81.Text, out _);
        volumeHint81.Text = valid ? volumeNotice81 ?? "输入即生效，按键音随同押数增强" : "请输入 0 到 1 之间的数";
        volumeHint81.Foreground = valid && volumeNotice81 == null ? Soft : Amber;
    }

    void SaveVolume81()
    {
        if (!volumeDirty81) return;
        var (bgm, hit) = audio.Volumes81;
        try
        {
            prefs.SaveVolumes81(bgm, hit);
            volumeDirty81 = false;
            volumeNotice81 = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            volumeNotice81 = "保存失败，本次调整仍然有效";
            if (!closed) TransportWarning("音量设置未能保存，本次调整仍然有效。");
        }
        HintVolume81();
    }

    void CloseVolume81()
    {
        if (!volumePanel81.IsVisible) return;
        volumePanel81.IsVisible = false;
        volumeButton81.Foreground = Text;
        volumeButton81.Background = ButtonBlue;
        bgmInput81.Text = ShowVolume81(CurrentDial92(true));
        hitInput81.Text = ShowVolume81(CurrentDial92(false));
        SaveVolume81();
        if (!closed && !modal) FocusEditor();
    }
}
