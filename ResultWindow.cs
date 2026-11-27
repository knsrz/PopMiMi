using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WpfButton = System.Windows.Controls.Button;
using WpfSize = System.Windows.Size;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace PopMiMi;

internal sealed class ResultWindow : Window
{
    private readonly string source;
    private readonly ChatClient chat;
    private readonly Func<AppSettings> currentSettings;
    private readonly Action openSettings;
    private readonly Dictionary<string, WpfButton> actionTabs = new();
    private readonly Dictionary<string, CachedAnswer> cachedResults = new();
    private sealed record CachedAnswer(string Text, string Model, string? Service);
    private readonly RowDefinition sourceRow;
    private readonly WpfTextBox original;
    private readonly WpfTextBox answer;
    private readonly WpfButton sourceToggle;
    private readonly WpfButton modelBadge;
    private readonly TextBlock modelBadgeText;
    private readonly WpfButton pinButton;
    private readonly Border progressTrack;
    private readonly Border progressBar;
    private readonly TranslateTransform progressTransform = new();
    private readonly TextBlock resultMeta = Ui.Text("", 12, false, "Brush.Muted");
    private readonly ContentControl statusIcon = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBlock status = Ui.Text("", 13, false, "Brush.Muted");
    private readonly WpfButton copy, retry, cancel, settingsButton;
    private readonly DispatcherTimer elapsedTimer;
    private readonly Stopwatch runStopwatch = new();
    private TextAction currentAction;
    private CancellationTokenSource? request;
    private CancellationTokenSource? copyFeedbackCts;
    private bool sourceExpanded;
    private bool closed;

    internal ResultWindow(TextAction action, string source, ChatClient chat,
        Func<AppSettings> currentSettings, Action openSettings, Native.Point? anchorPoint = null)
    {
        this.currentAction = action;
        this.source = source;
        this.chat = chat;
        this.currentSettings = currentSettings;
        this.openSettings = openSettings;

        Ui.Setup(this, $"PopMiMi · {action.Name}", 660, 600);
        MinWidth = 480;
        MinHeight = 440;

        if (anchorPoint is { } pt)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            SourceInitialized += (_, _) =>
                Native.PositionWindowNear(new WindowInteropHelper(this).Handle, pt, new WpfSize(Width, Height));
        }

        elapsedTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(200)
        };
        elapsedTimer.Tick += (_, _) => UpdateResultMeta();

        var grid = new Grid { Margin = new Thickness(20, 16, 20, 18) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sourceRow = new RowDefinition { Height = GridLength.Auto };
        grid.RowDefinitions.Add(sourceRow);
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Header: action switcher on left, model pill + pin button on right
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };

        var rightHeader = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(rightHeader, Dock.Right);

        modelBadgeText = new TextBlock
        {
            Text = "未配置模型",
            MaxWidth = 175,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        var badgeContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var settingsIcon = Icons.Create(Icons.Settings, 12.5, "Brush.Muted");
        if (settingsIcon is FrameworkElement se)
            se.Margin = new Thickness(0, 0, 5, 0);
        badgeContent.Children.Add(settingsIcon);
        badgeContent.Children.Add(modelBadgeText);

        modelBadge = new WpfButton
        {
            Content = badgeContent,
            ToolTip = "点击修改模型设置",
            Margin = new Thickness(0, 0, 6, 0)
        };
        Ui.ApplyButtonKind(modelBadge, ButtonKind.Chip);
        modelBadge.Click += (_, _) => this.openSettings();
        rightHeader.Children.Add(modelBadge);

        pinButton = Ui.IconButton(Icons.Pin, "窗口置顶", TogglePin);
        rightHeader.Children.Add(pinButton);
        header.Children.Add(rightHeader);

        var tabStrip = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        foreach (var item in currentSettings().Actions.Where(item => item.Enabled))
        {
            var tab = Ui.Button(item.Name, () => SwitchAction(item),
                item.Id == currentAction.Id ? ButtonKind.ChipSelected : ButtonKind.Chip,
                item.Icon);
            tab.Margin = new Thickness(0, 0, 6, 0);
            tab.MaxWidth = 130;
            Ui.TrimButtonLabel(tab);
            tab.ToolTip = item.Name;
            actionTabs[item.Id] = tab;
            tabStrip.Children.Add(tab);
        }
        var tabScroll = new ScrollViewer
        {
            Content = tabStrip,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false
        };
        header.Children.Add(tabScroll);
        header.Loaded += (_, _) =>
        {
            if (actionTabs.TryGetValue(currentAction.Id, out var selected))
                selected.BringIntoView();
        };
        grid.Children.Add(header);

        // Source card (collapsible)
        bool shortSource = source.Length <= 45 && !source.Contains('\n');
        sourceExpanded = !shortSource;

        original = TextArea("原文", readOnly: true);
        original.Text = source;
        original.MaxHeight = 140;

        var sourceHeader = new DockPanel { Margin = new Thickness(0, 0, 0, sourceExpanded ? 6 : 0) };
        sourceToggle = Ui.Button(sourceExpanded ? "收起" : "展开", ToggleSource, ButtonKind.Ghost,
            sourceExpanded ? Icons.ChevronUp : Icons.ChevronDown);
        sourceToggle.Padding = new Thickness(7, 2, 7, 2);
        sourceToggle.MinHeight = 24;
        sourceToggle.FontSize = 12;
        DockPanel.SetDock(sourceToggle, Dock.Right);
        sourceHeader.Children.Add(sourceToggle);

        var sourceTitleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        sourceTitleRow.Children.Add(Ui.Text("原文", 12, true, "Brush.Muted"));
        var sourceCount = Ui.Text($" · {source.Length} 字", 12, false, "Brush.Subtle");
        sourceCount.VerticalAlignment = VerticalAlignment.Center;
        sourceTitleRow.Children.Add(sourceCount);
        sourceHeader.Children.Add(sourceTitleRow);

        var sourceStack = new DockPanel();
        DockPanel.SetDock(sourceHeader, Dock.Top);
        sourceStack.Children.Add(sourceHeader);
        sourceStack.Children.Add(original);
        original.Visibility = sourceExpanded ? Visibility.Visible : Visibility.Collapsed;
        var sourceCard = Ui.Card(sourceStack, alt: true, padding: new Thickness(14, 10, 14, 10));
        sourceCard.MaxHeight = sourceExpanded ? 148 : 44;
        Grid.SetRow(sourceCard, 1);
        grid.Children.Add(sourceCard);

        // Store reference via Tag or closure inside ToggleSource
        void ApplySourceCollapsedState()
        {
            original.Visibility = sourceExpanded ? Visibility.Visible : Visibility.Collapsed;
            sourceHeader.Margin = new Thickness(0, 0, 0, sourceExpanded ? 6 : 0);
            sourceCard.MaxHeight = sourceExpanded ? 148 : 44;
            Ui.SetButtonContent(sourceToggle, sourceExpanded ? "收起" : "展开",
                sourceExpanded ? Icons.ChevronUp : Icons.ChevronDown, 12.5);
        }
        sourceToggle.Tag = (Action)ApplySourceCollapsedState;

        // Result card with streaming progress bar
        progressBar = new Border
        {
            Width = 140,
            Height = 2.5,
            CornerRadius = new CornerRadius(1.5),
            HorizontalAlignment = HorizontalAlignment.Left,
            RenderTransform = progressTransform
        };
        progressBar.SetResourceReference(Border.BackgroundProperty, "Brush.Accent");

        progressTrack = new Border
        {
            Height = 2.5,
            ClipToBounds = true,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 8),
            CornerRadius = new CornerRadius(1.5),
            Child = progressBar
        };
        progressTrack.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");

        var resultHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        resultMeta.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(resultMeta, Dock.Right);
        resultHeader.Children.Add(resultMeta);
        resultHeader.Children.Add(Ui.Text("处理结果", 12, true, "Brush.Muted"));

        answer = TextArea("处理结果", readOnly: false);

        var answerDock = new DockPanel();
        DockPanel.SetDock(progressTrack, Dock.Top);
        answerDock.Children.Add(progressTrack);
        DockPanel.SetDock(resultHeader, Dock.Top);
        answerDock.Children.Add(resultHeader);
        answerDock.Children.Add(answer);

        var answerCard = Ui.Card(answerDock, alt: false, padding: new Thickness(16, 12, 14, 12));
        answerCard.Margin = new Thickness(0, 12, 0, 0);
        Grid.SetRow(answerCard, 2);
        grid.Children.Add(answerCard);

        // Footer
        var footer = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.Add(actions);

        settingsButton = Ui.Button("打开设置", this.openSettings, ButtonKind.Secondary, Icons.Settings);
        retry = Ui.Button("重新生成", () => Run(forceRefresh: true), ButtonKind.Secondary, Icons.Retry);
        cancel = Ui.Button("停止", () => request?.Cancel(), ButtonKind.Secondary, Icons.Stop);
        copy = Ui.Button("复制结果", Copy, ButtonKind.Primary, Icons.Copy);

        foreach (var button in new[] { settingsButton, retry, cancel, copy })
        {
            button.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(button);
        }

        var statusWrap = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        statusIcon.Visibility = Visibility.Collapsed;
        status.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        statusWrap.Children.Add(statusIcon);
        statusWrap.Children.Add(status);
        footer.Children.Add(statusWrap);
        Grid.SetRow(footer, 3);
        grid.Children.Add(footer);
        Content = grid;

        answer.TextChanged += (_, _) =>
        {
            copy.IsEnabled = !string.IsNullOrEmpty(answer.Text);
            if (request is null)
                UpdateResultMeta();
        };

        ContentRendered += (_, _) =>
        {
            if (request is null && answer.Text.Length == 0 && status.Text.Length == 0)
                Run(forceRefresh: false);
        };

        Closed += (_, _) =>
        {
            closed = true;
            elapsedTimer.Stop();
            copyFeedbackCts?.Cancel();
            request?.Cancel();
        };

        PreviewKeyDown += OnWindowKeyDown;
        SetActions(running: false, canRetry: false, needsSettings: false);
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (request is not null)
                request.Cancel();
            else
                Close();
            e.Handled = true;
        }
        else if (e.Key == Key.F5 || (e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.Control))
        {
            if (request is null)
                Run(forceRefresh: true);
            e.Handled = true;
        }
        else if (e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            Copy();
            e.Handled = true;
        }
    }

    private void ToggleSource()
    {
        sourceExpanded = !sourceExpanded;
        if (sourceToggle.Tag is Action apply)
            apply();
    }

    private void TogglePin()
    {
        Topmost = !Topmost;
        Ui.ApplyButtonKind(pinButton, Topmost ? ButtonKind.ChipSelected : ButtonKind.Ghost);
        pinButton.ToolTip = Topmost ? "取消置顶" : "窗口置顶";
    }

    private void SwitchAction(TextAction next)
    {
        if (next.Id == currentAction.Id)
            return;

        if (answer.Text.Length > 0 || cachedResults.ContainsKey(currentAction.Id))
            CacheAnswer(currentAction.Id);
        request?.Cancel();
        request = null;
        elapsedTimer.Stop();
        runStopwatch.Stop();
        SetRunningIndicator(false);
        copyFeedbackCts?.Cancel();
        Ui.SetButtonContent(copy, "复制结果", Icons.Copy, 14, "Brush.AccentInk", "Brush.AccentInk");

        currentAction = next;
        Title = $"PopMiMi · {currentAction.Name}";
        foreach (var pair in actionTabs)
            Ui.ApplyButtonKind(pair.Value, pair.Key == currentAction.Id ? ButtonKind.ChipSelected : ButtonKind.Chip);

        if (cachedResults.TryGetValue(currentAction.Id, out var cached))
        {
            answer.IsReadOnly = false;
            answer.Text = cached.Text;
            RefreshModelBadge(cached.Model, cached.Service);
            Report("已切换到缓存结果。");
            SetActions(running: false, canRetry: true, needsSettings: false);
            UpdateResultMeta();
            return;
        }

        answer.IsReadOnly = false;
        answer.Text = "";
        Run(forceRefresh: false);
    }

    private void CacheAnswer(string actionId) =>
        cachedResults[actionId] = new(answer.Text, modelBadgeText.Text, modelBadge.Tag as string);

    private static WpfTextBox TextArea(string name, bool readOnly)
    {
        var box = new WpfTextBox
        {
            IsReadOnly = readOnly,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontSize = readOnly ? 13.5 : 14.5,
            Padding = new Thickness(0, 2, 6, 2)
        };
        box.SetResourceReference(FrameworkElement.StyleProperty, "PopEditorTextBox");
        AutomationProperties.SetName(box, name);
        return box;
    }

    private void RefreshModelBadge(string model, string? service)
    {
        modelBadgeText.Text = model;
        modelBadge.Tag = service;
        modelBadge.ToolTip = service is null ? "点击配置模型服务" : $"服务：{service} · {model}";
    }

    private async void Run(bool forceRefresh)
    {
        if (closed)
            return;

        if (request is not null)
        {
            request.Cancel();
            request = null;
        }

        if (forceRefresh)
            cachedResults.Remove(currentAction.Id);

        var settings = currentSettings();
        var actionForRun = settings.Actions.FirstOrDefault(action => action.Id == currentAction.Id) ?? currentAction;
        var profile = settings.ResolveProfile(actionForRun);
        RefreshModelBadge(profile?.Configured == true ? profile.Model : "未配置模型", profile?.Name);
        if (profile?.Configured != true)
        {
            Report("请先配置模型服务，再重新生成。", StatusKind.Error);
            SetActions(running: false, canRetry: true, needsSettings: true);
            return;
        }

        using var cancellation = new CancellationTokenSource();
        request = cancellation;

        answer.IsReadOnly = true;
        answer.Text = "";
        runStopwatch.Restart();
        elapsedTimer.Start();
        SetRunningIndicator(true);
        Report("正在连接模型…");
        SetActions(running: true, canRetry: false, needsSettings: false);
        UpdateResultMeta();

        var pendingBuffer = new StringBuilder();
        var bufferLock = new object();
        int flushScheduled = 0;

        void FlushBuffer(bool allowCanceled = false)
        {
            string chunk;
            lock (bufferLock)
            {
                if (pendingBuffer.Length == 0)
                {
                    Volatile.Write(ref flushScheduled, 0);
                    return;
                }
                chunk = pendingBuffer.ToString();
                pendingBuffer.Clear();
                Volatile.Write(ref flushScheduled, 0);
            }

            if (closed || request != cancellation || (!allowCanceled && cancellation.IsCancellationRequested))
                return;

            bool nearBottom = answer.VerticalOffset + answer.ViewportHeight >= answer.ExtentHeight - 28;
            answer.AppendText(chunk);
            if (nearBottom)
                answer.ScrollToEnd();

            Report("正在生成内容…");
            UpdateResultMeta();
        }

        try
        {
            string response = await chat.RunStreamingAsync(
                profile,
                actionForRun,
                source,
                onDelta: chunk =>
                {
                    lock (bufferLock)
                        pendingBuffer.Append(chunk);

                    if (Interlocked.Exchange(ref flushScheduled, 1) == 0)
                    {
                        _ = Dispatcher.InvokeAsync(() => FlushBuffer(), DispatcherPriority.Normal);
                    }
                },
                onThinking: () =>
                {
                    _ = Dispatcher.InvokeAsync(() =>
                    {
                        if (!closed && request == cancellation)
                            Report("模型思考中…");
                    }, DispatcherPriority.Normal);
                },
                cancellation.Token);

            if (closed || request != cancellation)
                return;

            lock (bufferLock)
                pendingBuffer.Clear();

            answer.Text = response;
            CacheAnswer(actionForRun.Id);
            runStopwatch.Stop();
            Report($"已完成（{runStopwatch.Elapsed.TotalSeconds:0.0}s），可编辑后复制。", StatusKind.Success);
            SetActions(running: false, canRetry: true, needsSettings: false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (!closed && request == cancellation)
            {
                FlushBuffer(allowCanceled: true);
                runStopwatch.Stop();
                if (answer.Text.Length > 0)
                    CacheAnswer(actionForRun.Id);
                Report("已停止生成。");
                SetActions(running: false, canRetry: true, needsSettings: false);
            }
        }
        catch (InvalidOperationException error)
        {
            if (!closed && request == cancellation)
            {
                FlushBuffer(allowCanceled: true);
                runStopwatch.Stop();
                if (answer.Text.Length > 0)
                    CacheAnswer(actionForRun.Id);
                Report(error.Message, StatusKind.Error);
                SetActions(running: false, canRetry: true, needsSettings: true);
            }
        }
        finally
        {
            if (request == cancellation)
            {
                request = null;
                elapsedTimer.Stop();
                SetRunningIndicator(false);
                if (!closed)
                {
                    answer.IsReadOnly = false;
                    UpdateResultMeta();
                }
            }
        }
    }

    private void SetRunningIndicator(bool running)
    {
        if (running)
        {
            progressTrack.Visibility = Visibility.Visible;
            var anim = new DoubleAnimation(-140, 620, TimeSpan.FromMilliseconds(1150))
            {
                RepeatBehavior = RepeatBehavior.Forever
            };
            progressTransform.BeginAnimation(TranslateTransform.XProperty, anim);
        }
        else
        {
            progressTransform.BeginAnimation(TranslateTransform.XProperty, null);
            progressTrack.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateResultMeta()
    {
        if (request is not null)
        {
            string lenInfo = answer.Text.Length > 0 ? $" · {answer.Text.Length} 字" : "";
            resultMeta.Text = $"生成中 {runStopwatch.Elapsed.TotalSeconds:0.0}s{lenInfo}";
        }
        else
        {
            resultMeta.Text = answer.Text.Length > 0 ? $"{answer.Text.Length} 字" : "";
        }
    }

    private async void Copy()
    {
        if (answer.Text.Length == 0)
            return;

        bool copied = await ClipboardExchange.WriteTextAsync(new WindowInteropHelper(this).Handle, answer.Text);
        if (closed)
            return;

        if (!copied)
        {
            Report("剪贴板正忙，请再次点击复制。", StatusKind.Error);
            return;
        }

        Report("已复制到剪贴板。", StatusKind.Success);
        copyFeedbackCts?.Cancel();
        var cts = new CancellationTokenSource();
        copyFeedbackCts = cts;
        Ui.SetButtonContent(copy, "已复制", Icons.Check, 14, "Brush.AccentInk", "Brush.AccentInk");
        try
        {
            await Task.Delay(1500, cts.Token);
            if (!closed && !cts.IsCancellationRequested)
                Ui.SetButtonContent(copy, "复制结果", Icons.Copy, 14, "Brush.AccentInk", "Brush.AccentInk");
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (copyFeedbackCts == cts)
                copyFeedbackCts = null;
            cts.Dispose();
        }
    }

    private enum StatusKind
    {
        Info,
        Success,
        Error
    }

    private void Report(string message, StatusKind kind = StatusKind.Info)
    {
        status.Text = message;
        switch (kind)
        {
            case StatusKind.Success:
                status.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Success");
                statusIcon.Content = Icons.Create(Icons.Check, 14, "Brush.Success");
                statusIcon.Visibility = Visibility.Visible;
                break;
            case StatusKind.Error:
                status.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Error");
                statusIcon.Content = Icons.Create(Icons.AlertCircle, 14, "Brush.Error");
                statusIcon.Visibility = Visibility.Visible;
                break;
            default:
                status.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Muted");
                statusIcon.Visibility = Visibility.Collapsed;
                break;
        }
    }

    private void SetActions(bool running, bool canRetry, bool needsSettings)
    {
        settingsButton.Visibility = needsSettings ? Visibility.Visible : Visibility.Collapsed;
        retry.Visibility = !running && canRetry ? Visibility.Visible : Visibility.Collapsed;
        cancel.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        copy.IsEnabled = answer.Text.Length > 0;
    }
}
