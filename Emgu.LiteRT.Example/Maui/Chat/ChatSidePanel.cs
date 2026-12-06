//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System.Diagnostics;
using Emgu.LiteRT.LM.Chat;
using Emgu.LiteRT.LM.Maui;
using Microsoft.Maui.Controls.Shapes;

namespace Maui.Demo.Lite;

/// <summary>
/// The chat page's side panel on a wide window, as the Emgu CV demo's chat page (its ChatShowcasePage): MODEL with a
/// NEW CHAT pill, the chosen model with its badge and state, the models as radio rows (opened with the chevron),
/// PERFORMANCE (the last and average reply times, the replies), and "View the C# behind this". The saved chats and the
/// settings open from the header's pills. The model is chosen with the library's ChatPage.SelectModel; the panel looks
/// at the page once a second while it is shown and redraws when the model, its download or the replies changed.
/// </summary>
internal sealed class ChatSidePanel : ContentView
{
    private readonly ChatPage _page;
    private readonly Action _newChat;
    private readonly Action _showCode;
    private readonly VerticalStackLayout _rows = new VerticalStackLayout { Spacing = 0, IsVisible = false };
    private readonly Label _summaryName, _summaryDetail, _summaryBadge, _stateLabel, _engineLabel, _last, _average, _count;
    private readonly Border _summaryBadgeBorder;
    private readonly BoxView _stateDot;
    private readonly View _chevron;
    private IDispatcherTimer _timer;
    private string _shown;

    // The reply times of the chosen model (Emgu CV's: from send to answer, loading not counted).
    private readonly List<double> _replySeconds = new List<double>();
    private ChatModelOption _timedModel;
    private Stopwatch _reply;

    public ChatSidePanel(ChatPage page, Action newChat, Action showCode)
    {
        _page = page;
        _newChat = newChat;
        _showCode = showCode;

        // MODEL, and the NEW CHAT pill.
        var modelHeader = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        modelHeader.Add(SectionLabel("Model"), 0, 0);
        modelHeader.Add(ActionPill("New chat", () => _newChat()), 1, 0);

        // The chosen model: name, detail, badge, and the chevron that opens the list.
        _summaryName = new Label { FontFamily = Theme.TitleFont, FontSize = 16, TextColor = Theme.PrimaryText, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 };
        _summaryDetail = new Label { FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.SecondaryText, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 };
        (_summaryBadgeBorder, _summaryBadge) = Badge("", Theme.SecondaryText);
        _chevron = Theme.MakeIcon(Theme.GlyphExpandMore, Theme.PrimaryText, 18);
        var chevronDisc = new Border
        {
            WidthRequest = 30,
            HeightRequest = 30,
            BackgroundColor = Theme.TileBackground,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(15) },
            VerticalOptions = LayoutOptions.Center,
            Content = _chevron
        };
        var summary = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        summary.Add(new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center, Children = { _summaryName, _summaryDetail } }, 0, 0);
        summary.Add(new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center, Children = { _summaryBadgeBorder, chevronDisc } }, 1, 0);
        SemanticProperties.SetDescription(summary, "Show the models");
        summary.OnTap(async () =>
        {
            _rows.IsVisible = !_rows.IsVisible;
            SemanticProperties.SetDescription(summary, _rows.IsVisible ? "Hide the models" : "Show the models");
            await _chevron.RotateToAsync(_rows.IsVisible ? 180 : 0, 160, Easing.CubicOut);
        });

        // Its state: a dot and one line.
        _stateDot = new BoxView { WidthRequest = 6, HeightRequest = 6, CornerRadius = 3, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 5, 0, 0) };
        _stateLabel = new Label { FontFamily = Theme.BodyFont, FontSize = 12, TextColor = Theme.SecondaryText, LineBreakMode = LineBreakMode.WordWrap };
        var state = new Grid { ColumnSpacing = 7, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        state.Add(_stateDot, 0, 0);
        state.Add(_stateLabel, 1, 0);

        var modelSection = new VerticalStackLayout { Spacing = 12, Children = { modelHeader, summary, state, _rows } };

        // PERFORMANCE: three tiles and a note.
        _engineLabel = new Label { FontFamily = Theme.TitleFont, FontSize = 12, TextColor = Theme.SecondaryText, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center };
        var perfHeader = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        perfHeader.Add(SectionLabel("Performance"), 0, 0);
        perfHeader.Add(_engineLabel, 1, 0);
        var tiles = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        View t1, t2, t3;
        (t1, _last) = PerfTile("last reply");
        (t2, _average) = PerfTile("average");
        (t3, _count) = PerfTile("replies");
        tiles.Add(t1, 0, 0);
        tiles.Add(t2, 1, 0);
        tiles.Add(t3, 2, 0);
        var perfSection = new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                perfHeader,
                tiles,
                new Label { Text = "Time from send to the end of the answer for this model, measured on this device. Download and loading are not counted.", FontFamily = Theme.BodyFont, FontSize = 12, TextColor = Theme.MutedText }
            }
        };

        // The C# behind it.
        var codeRow = new Grid { ColumnSpacing = 10, Padding = new Thickness(0, 6), ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        codeRow.Add(new Label { Text = "</>", FontFamily = Theme.TitleFont, FontSize = 14, TextColor = Theme.PrimaryText, VerticalOptions = LayoutOptions.Center }, 0, 0);
        codeRow.Add(new Label { Text = "View the C# behind this", FontFamily = Theme.TitleFont, FontSize = 14, TextColor = Theme.PrimaryText, VerticalOptions = LayoutOptions.Center }, 1, 0);
        codeRow.Add(Theme.MakeIcon(Theme.GlyphChevronRight, Theme.MutedText, 18), 2, 0);
        SemanticProperties.SetDescription(codeRow, "View the C# behind this");
        codeRow.OnTap(() => _showCode());

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Spacing = 20,
                Children = { modelSection, Hairline(), perfSection, Hairline(), codeRow }
            }
        };
    }

    /// <summary>Start watching the page (it appeared).</summary>
    public void Start()
    {
        Refresh();
        if (_timer != null || Dispatcher == null)
            return;
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (s, e) => Refresh();
        _timer.Start();
    }

    /// <summary>Stop watching (the page is hidden).</summary>
    public void Stop()
    {
        _timer?.Stop();
        _timer = null;
    }

    /// <summary>A reply is starting (the model is loaded): its time is counted from here.</summary>
    public void ReplyStarted() => _reply = Stopwatch.StartNew();

    /// <summary>The reply is done: its time goes into the tiles.</summary>
    public void ReplyFinished()
    {
        if (_reply == null)
            return;
        _reply.Stop();
        if (_timedModel != _page.SelectedModel)
        {
            _replySeconds.Clear();
            _timedModel = _page.SelectedModel;
        }
        _replySeconds.Add(_reply.Elapsed.TotalSeconds);
        _reply = null;
        Refresh();
    }

    // Draw again if anything shown changed.
    public void Refresh()
    {
        ChatModelOption chosen = _page.SelectedModel;
        // A new model's reply times start again (as Emgu CV's).
        if (chosen != _timedModel)
        {
            _replySeconds.Clear();
            _timedModel = chosen;
        }
        string signature = string.Join("|", (chosen?.Id ?? "") + _page.SelectedBackend, _page.ModelReady, _page.IsWorking, _replySeconds.Count,
            string.Join(",", _page.Options.Models.Select(m => m.DisplayName + ":" + Status(m))));
        if (signature == _shown)
            return;
        _shown = signature;

        if (chosen != null)
        {
            _summaryName.Text = chosen.DisplayName + BackendSuffix(chosen, _page.SelectedBackend);
            _summaryDetail.Text = chosen.CurrentDetail;
            string status = Status(chosen);
            _summaryBadge.Text = BadgeText(status);
            _summaryBadge.TextColor = status == "missing" ? Theme.SecondaryText : Theme.PrimaryText;
        }
        _summaryBadgeBorder.IsVisible = chosen != null;
        (string stateText, Color dot) = StateLine(chosen);
        _stateLabel.Text = stateText;
        _stateDot.Color = dot;
        _engineLabel.Text = chosen == null ? "" : chosen.RunsOnDevice ? "LiteRT-LM · on device" : chosen.IsCloud ? "In the cloud" : "On your server";

        _last.Text = _replySeconds.Count == 0 ? "—" : FormatSeconds(_replySeconds[^1]);
        _average.Text = _replySeconds.Count == 0 ? "—" : FormatSeconds(_replySeconds.Average());
        _count.Text = _replySeconds.Count.ToString();

        BuildRows(chosen);
    }

    private void BuildRows(ChatModelOption chosen)
    {
        _rows.Children.Clear();
        bool first = true;
        foreach (ChatModelOption option in _page.Options.Models)
            foreach (string backend in option.Backends.Count == 0 ? new List<string> { "cpu" } : option.Backends.ToList())
            {
                if (!first)
                    _rows.Children.Add(Hairline());
                first = false;
                _rows.Children.Add(ModelRow(option, backend, option == chosen && backend == _page.SelectedBackend));
            }
        _rows.Children.Add(Hairline());
        var note = new Grid { ColumnSpacing = 10, Padding = new Thickness(0, 14, 0, 0), ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        note.Add(Theme.MakeIcon(Theme.GlyphInfo, Theme.SecondaryText, 16), 0, 0);
        note.Add(new Label { Text = "Larger models answer better but generate more slowly, and each one downloads separately. Cloud and server models send your messages away from the device.", FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.SecondaryText }, 1, 0);
        _rows.Children.Add(note);
    }

    private View ModelRow(ChatModelOption option, string backend, bool selected)
    {
        var radio = new Border
        {
            WidthRequest = 22,
            HeightRequest = 22,
            BackgroundColor = Colors.Transparent,
            Stroke = selected ? Theme.Accent : Theme.MutedText,
            StrokeThickness = selected ? 6 : 1.5,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(11) },
            VerticalOptions = LayoutOptions.Center
        };
        var name = new Label { Text = option.DisplayName + BackendSuffix(option, backend), FontFamily = Theme.TitleFont, FontSize = 16, TextColor = Theme.PrimaryText, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 };
        var detail = new Label { Text = option.CurrentDetail, FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.SecondaryText, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 2 };
        string status = Status(option);
        (Border badge, _) = Badge(BadgeText(status), status == "missing" ? Theme.SecondaryText : Theme.PrimaryText);

        var grid = new Grid
        {
            ColumnSpacing = 12,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        grid.Add(radio, 0, 0);
        grid.Add(new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center, Children = { name, detail } }, 1, 0);
        grid.Add(badge, 2, 0);
        var row = new Border { BackgroundColor = Colors.Transparent, Stroke = Colors.Transparent, StrokeThickness = 0, Padding = new Thickness(0, 14), Content = grid };
        SemanticProperties.SetDescription(row, "Use " + name.Text);
        row.OnTap(() =>
        {
            if (selected || _page.IsWorking)
                return;
            _page.SelectModel(option, backend);
            Refresh();
        });
        return row;
    }

    // "ready" (on the device, its file there or none needed), "missing" (to download), "cloud" or "server".
    private static string Status(ChatModelOption option)
    {
        if (!option.RunsOnDevice)
            return option.IsCloud ? "cloud" : "server";
        var file = option.ModelFile;
        if (file == null)
            return "ready";
        try
        {
            if (file.IsLocalFileVerified || (File.Exists(file.LocalFile) && new FileInfo(file.LocalFile).Length > 0))
                return "ready";
        }
        catch (Exception)
        {
        }
        return "missing";
    }

    private static string BadgeText(string status) => status switch
    {
        "ready" => "Installed",
        "missing" => "Not installed",
        "cloud" => "Cloud",
        _ => "Server"
    };

    private (string, Color) StateLine(ChatModelOption chosen)
    {
        if (chosen == null)
            return ("No model chosen", Theme.MutedText);
        if (_page.IsWorking)
            return ("Working...", Theme.Success);
        if (!chosen.RunsOnDevice)
            return (chosen.IsCloud ? "In the cloud · your messages are sent to it" : "On your server · your messages are sent to it", Theme.Success);
        if (_page.ModelReady)
            return ("Loaded · runs entirely on this device", Theme.Success);
        return Status(chosen) == "missing"
            ? ("Not downloaded · downloads with your first message", Theme.MutedText)
            : ("Downloaded · loads with your first message", Theme.Success);
    }

    private static string BackendSuffix(ChatModelOption option, string backend) =>
        option.Backends.Count > 1 && !string.IsNullOrEmpty(backend) ? " · " + backend.ToUpperInvariant() : "";

    private static string FormatSeconds(double s) => s < 10 ? $"{s:0.0} s" : $"{s:0} s";

    private static Label SectionLabel(string text) => new Label
    {
        Text = text.ToUpperInvariant(),
        FontFamily = Theme.BodyFont,
        FontSize = 11,
        CharacterSpacing = 1.6,
        TextColor = Theme.MutedText,
        VerticalOptions = LayoutOptions.Center
    };

    private static View ActionPill(string text, Action onTap)
    {
        var pill = new Border
        {
            BackgroundColor = Theme.PageBackground,
            Stroke = Theme.RowBorder,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(100) },
            Padding = new Thickness(14, 7),
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { Text = text.ToUpperInvariant(), FontFamily = Theme.TitleFont, FontSize = 11, CharacterSpacing = 1.4, TextColor = Theme.PrimaryText }
        };
        SemanticProperties.SetDescription(pill, text);
        pill.OnTap(onTap);
        return pill;
    }

    private static (Border, Label) Badge(string text, Color textColor)
    {
        var label = new Label { Text = text, FontFamily = Theme.BodyFont, FontSize = 12, CharacterSpacing = 0.5, TextColor = textColor };
        var border = new Border
        {
            BackgroundColor = Theme.TileBackground,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
            Padding = new Thickness(12, 5),
            VerticalOptions = LayoutOptions.Center,
            Content = label
        };
        return (border, label);
    }

    private static (View, Label) PerfTile(string caption)
    {
        var value = new Label { Text = "—", FontFamily = Theme.TitleFont, FontSize = 17, TextColor = Theme.PrimaryText };
        var tile = new Border
        {
            BackgroundColor = Theme.PageBackground,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(12) },
            Padding = new Thickness(12, 10),
            Content = new VerticalStackLayout { Spacing = 2, Children = { value, new Label { Text = caption, FontFamily = Theme.BodyFont, FontSize = 11, TextColor = Theme.MutedText } } }
        };
        return (tile, value);
    }

    private static BoxView Hairline() => new BoxView { HeightRequest = 1, Color = Theme.RowBorder };
}
