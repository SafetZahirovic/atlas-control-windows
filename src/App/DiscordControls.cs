using System.Text.Json;
using AtlasControl.Windows;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AtlasControl;

internal sealed partial class OptionalApps
{
    private bool _voiceExpanded = true, _textExpanded = true, _serversExpanded;

    private static void IconContent(Button button, string label, string icon)
    {
        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 9,
            Children = { Ui.Icon(icon, 20), Ui.Text(label) }
        };
        AutomationProperties.SetName(button, label);
    }

    private static Button IconButton(string label, string icon, Action click)
    {
        var button = Button(label, click);
        IconContent(button, label, icon);
        return button;
    }

    private static Control Section(string title, List<Control> rows, bool expanded, Action<bool> changed)
    {
        var content = rows.Count > 0 ? (Control)Ui.CardOf(rows) : Ui.Note("No channels available.");
        content.IsVisible = expanded;
        var label = Ui.Text($"{title} · {rows.Count}", 14, Ui.Dim, true);
        label.VerticalAlignment = VerticalAlignment.Center;
        var arrow = new ContentControl
        {
            Content = Ui.Icon(expanded ? "Down" : "Go", 16), Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center
        };
        var row = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8, Children = { label, arrow } };
        Grid.SetColumn(arrow, 1);
        var header = new Button
        {
            Content = row, Tag = Ui.Nav, Background = Brushes.Transparent, Padding = new(14, 0), Margin = new(-10, 6, -10, 0),
            Height = 42, CornerRadius = new(8), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
            Foreground = Ui.Dim
        };
        AutomationProperties.SetName(header, $"{title} ({rows.Count})");
        AutomationProperties.SetHelpText(header, expanded ? "Expanded. Press A to collapse." : "Collapsed. Press A to expand.");
        header.Click += (_, _) =>
        {
            content.IsVisible = !content.IsVisible;
            arrow.Content = Ui.Icon(content.IsVisible ? "Down" : "Go", 16);
            AutomationProperties.SetHelpText(header, content.IsVisible ? "Expanded. Press A to collapse." : "Collapsed. Press A to expand.");
            changed(content.IsVisible);
        };
        return new StackPanel { Spacing = 4, Children = { header, content } };
    }

    private static Control RowIcon(string name) => new ContentControl
    {
        Content = Ui.Icon(name, 20), Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center
    };

    private static Control ChannelTile(string icon, bool accent = false) => new Border
    {
        Width = 34, Height = 34, CornerRadius = new(10),
        Background = accent ? Brush.Parse("#1F5FD0C5") : Brush.Parse("#16FFFFFF"),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new ContentControl
        {
            Content = Ui.Icon(icon, 18), Foreground = accent ? Ui.Accent : Ui.Dim,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
        }
    };

    /// <summary>A whole row inside a card that opens another page or does one action.</summary>
    private static Button LinkRow(Control? leading, string title, string? sub, Action click, bool chevron = true, string chevronIcon = "Go")
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Text(title));
        if (sub is not null) text.Children.Add(Ui.Text(sub, 13, Ui.Dim));
        var content = new Grid
        {
            ColumnSpacing = 12, MinHeight = sub is null ? 52 : 60,
            ColumnDefinitions = new((leading is null ? "*" : "Auto,*") + (chevron ? ",Auto" : ""))
        };
        var column = 0;
        if (leading is not null)
        {
            leading.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(leading);
            column = 1;
        }
        Grid.SetColumn(text, column);
        content.Children.Add(text);
        if (chevron)
        {
            var arrow = Ui.Icon(chevronIcon, 18);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(arrow, ++column);
            content.Children.Add(arrow);
        }
        var button = new Button
        {
            Content = content, Tag = Ui.Nav, Padding = new(14, 0), Margin = new(-14, 0), Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, CornerRadius = new(8)
        };
        button.Click += (_, _) => click();
        AutomationProperties.SetName(button, title);
        return button;
    }

    internal Control CallCard(JsonElement? initial = null, bool compact = false)
    {
        var dot = new Border
        {
            Width = 9, Height = 9, CornerRadius = new(5), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 1, 0, 0),
            BorderBrush = Ui.Dim, BorderThickness = new Thickness(1.5)
        };
        var title = Ui.Text(compact ? "Discord call" : "Not in a voice call", 15, bold: true);
        var sub = Ui.Text("", 13, Ui.Dim);
        var heading = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, sub } };
        var compactStatus = Ui.Text("", 13, Ui.Dim);
        compactStatus.VerticalAlignment = VerticalAlignment.Center;
        var top = new Grid { ColumnDefinitions = new(compact ? "Auto,*,Auto" : "Auto,*"), ColumnSpacing = 10, Children = { dot, heading } };
        Grid.SetColumn(heading, 1);
        if (compact) { Grid.SetColumn(compactStatus, 2); top.Children.Add(compactStatus); }
        var members = new StackPanel { Spacing = 6 };
        var note = Ui.Note("");
        var mute = IconButton("Mute", "Mic", () => { });
        AutomationProperties.SetName(mute, "Mute microphone");
        var deafen = IconButton("Deafen", "Headphones", () => { });
        var leave = IconButton("Leave call", "LeaveCall", () => { });
        var controls = new UniformGrid { Rows = 1, ColumnSpacing = 6, Children = { mute, deafen, leave } };
        var inner = new StackPanel { Spacing = 10 };
        inner.Children.Add(top);
        inner.Children.Add(controls);
        if (!compact) { inner.Children.Add(note); inner.Children.Add(members); }
        var card = Ui.CardOf(new Border { Padding = new(0, 12), Child = inner });
        if (compact) card.IsVisible = false;
        var busy = false;
        var active = false;
        string? roster = null;

        void Fill(JsonElement state)
        {
            if (state.TryGetProperty("signedIn", out var signedIn) && !signedIn.GetBoolean())
            {
                if (compact) { card.IsVisible = false; return; }
                title.Text = "Signed out";
                sub.IsVisible = false;
                dot.Background = Brushes.Transparent;
                dot.BorderBrush = Ui.Dim;
                dot.BorderThickness = new Thickness(1.5);
                controls.IsVisible = false;
                note.IsVisible = false;
                members.Children.Clear();
                roster = null;
                return;
            }
            var muted = state.TryGetProperty("selfMuted", out var m) && m.GetBoolean();
            var deafened = state.TryGetProperty("selfDeafened", out var d) && d.GetBoolean();
            IconContent(mute, muted ? "Unmute" : "Mute", muted ? "MicOff" : "Mic");
            AutomationProperties.SetName(mute, muted ? "Unmute microphone" : "Mute microphone");
            IconContent(deafen, deafened ? "Undeafen" : "Deafen", deafened ? "HeadphonesOff" : "Headphones");
            mute.Classes.Set("accent", muted);
            deafen.Classes.Set("accent", deafened);
            var inCall = state.TryGetProperty("voice", out var voice) && voice.ValueKind == JsonValueKind.Object;
            if (compact)
            {
                card.IsVisible = inCall;
                if (!inCall) { members.Children.Clear(); roster = null; return; }
            }
            if (!inCall && leave.IsFocused) mute.Focus();
            leave.IsEnabled = inCall;
            var channelName = inCall ? voice.GetProperty("name").GetString() : null;
            title.Text = compact ? channelName! : inCall ? "In call · " + channelName : "Not in a voice call";
            sub.Text = inCall ? "Voice channel" : "Join one from a server below.";
            sub.IsVisible = !compact;
            compactStatus.Text = deafened ? "In call · Deafened" : muted ? "In call · Muted" : "In call";
            compactStatus.IsVisible = compact && inCall;
            dot.Background = inCall ? Ui.Accent : Brushes.Transparent;
            dot.BorderBrush = inCall ? null : Ui.Dim;
            dot.BorderThickness = inCall ? new Thickness(0) : new Thickness(1.5);
            note.Text = state.TryGetProperty("serverMuted", out var serverMuted) && serverMuted.GetBoolean()
                ? "A server moderator has muted your microphone."
                : muted ? "Your microphone is muted." : "Your microphone is unmuted.";
            note.IsVisible = inCall && !compact;
            members.IsVisible = inCall && !compact;
            if (compact) { members.Children.Clear(); roster = null; return; }
            var nextRoster = inCall && voice.TryGetProperty("participants", out var participants) ? participants.GetRawText() : "[]";
            if (nextRoster == roster) return;
            roster = nextRoster;
            members.Children.Clear();
            using var people = JsonDocument.Parse(nextRoster);
            foreach (var person in people.RootElement.EnumerateArray())
            {
                var self = person.GetProperty("self").GetBoolean();
                var quiet = person.GetProperty("muted").GetBoolean();
                var deaf = person.GetProperty("deafened").GetBoolean();
                var speaking = person.GetProperty("speaking").GetBoolean();
                var name = person.GetProperty("name").GetString() ?? "Unknown user";
                var label = name + (self ? " (you)" : "");
                var status = deaf ? "Deafened" : quiet ? "Muted" : speaking ? "Speaking" : "Listening";
                var avatar = Ui.Monogram(name, 24);
                var nameText = Ui.Text(label, 14);
                nameText.VerticalAlignment = VerticalAlignment.Center;
                var statusText = Ui.Text(status, 13, speaking && !quiet && !deaf ? Ui.Accent : Ui.Dim);
                statusText.VerticalAlignment = VerticalAlignment.Center;
                var row = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 10, MinHeight = 30, Children = { avatar } };
                Grid.SetColumn(nameText, 1);
                row.Children.Add(nameText);
                Grid.SetColumn(statusText, 2);
                row.Children.Add(statusText);
                AutomationProperties.SetName(row, label + ", " + status);
                members.Children.Add(row);
            }
            if (inCall && members.Children.Count == 0) members.Children.Add(Ui.Note("Waiting for call participants…"));
        }

        async Task Refresh(string? action = null)
        {
            if (busy || !active) return;
            busy = true;
            try
            {
                if (action is not null) await _discord.Call(action);
                var state = await _discord.Call("call");
                if (active) Fill(state);
            }
            catch (Exception) { if (active) note.Text = "Call status unavailable. Reconnecting…"; }
            finally
            {
                busy = false;
                if (active) { mute.IsEnabled = deafen.IsEnabled = true; }
            }
        }
        mute.Click += async (_, _) => await Refresh("mute");
        deafen.Click += async (_, _) => await Refresh("deafen");
        leave.Click += async (_, _) => await Refresh("leave");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += async (_, _) => await Refresh();
        card.AttachedToVisualTree += async (_, _) =>
        {
            active = true;
            if (OperatingSystem.IsWindows()) { timer.Start(); await Refresh(); }
        };
        card.DetachedFromVisualTree += (_, _) => { active = false; timer.Stop(); };
        if (initial is { } state) Fill(state);
        return card;
    }

    internal async void AudioBalance()
    {
        var loading = Ui.Stack(host.Head("Discord audio", "Reading volume levels…"));
        var left = false;
        loading.DetachedFromVisualTree += (_, _) => left = true;
        Show(Discord, loading);
        try
        {
            var mix = OperatingSystem.IsWindows()
                ? await Task.Run(() => Sound.Mix()) : new SoundMix(100, 100, 0, 0);
            if (left) return;
            var note = Ui.Note("Other Windows audio includes games, media and system sounds. Master volume and existing app mute switches still apply.");
            Control Level(string label, int value, bool discord)
            {
                var slider = Ui.Slide(label, 0, 100, 5);
                slider.Slider.Value = value;
                slider.Value.Text = value + " %";
                AutomationProperties.SetName(slider.Slider, label);
                var pending = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
                pending.Tick += async (_, _) =>
                {
                    pending.Stop();
                    if (discord) Settings.DiscordVolume = (int)slider.Slider.Value;
                    else Settings.OtherAppsVolume = (int)slider.Slider.Value;
                    host.Machine.SaveOptionalApps();
                    try { if (OperatingSystem.IsWindows()) await Task.Run(() => Sound.Mix(Settings.DiscordVolume, Settings.OtherAppsVolume, true)); }
                    catch (Exception) { note.Text = "Couldn’t change audio levels. Check your output device and try again."; }
                };
                slider.Slider.ValueChanged += (_, e) =>
                {
                    slider.Value.Text = (int)e.NewValue + " %";
                    pending.Stop(); pending.Start();
                };
                return slider.Row;
            }
            Page("Discord audio", "Balance chat and other apps", Discord,
                CallCard(compact: true),
                Ui.CardOf(Level("Discord volume", Settings.DiscordVolume ?? mix.Discord, true),
                    Level("Other Windows audio", Settings.OtherAppsVolume ?? mix.Others, false)),
                note);
        }
        catch (Exception)
        {
            if (!left) Page("Discord audio", "Audio unavailable", Discord,
                Ui.Note("Check your Windows output device."), Button("Try again", AudioBalance));
        }
    }
}
