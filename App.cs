using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using WpfApplication = System.Windows.Application;

namespace PopMiMi;

internal sealed class App : WpfApplication
{
    private const string ActivationEventName = @"Local\PopMiMi.Desktop.Activate";
    private const string ShowSettingsArgument = "--settings";

    private readonly ChatClient chat = new();
    private readonly SemaphoreSlim selectionGate = new(1);
    private AppSettings settings = AppSettings.Empty;
    private string? settingsNotice;
    private ToolbarWindow toolbar = null!;
    private Forms.NotifyIcon tray = null!;
    private Forms.ContextMenuStrip trayMenu = null!;
    private Forms.ToolStripMenuItem trayHeaderItem = null!;
    private Forms.ToolStripMenuItem pauseItem = null!;
    private Drawing.Icon trayIcon = null!;
    private DesktopEvents? desktopEvents;
    private EventWaitHandle? activationSignal;
    private CancellationTokenSource? activationLoopCts;
    private SettingsWindow? settingsWindow;
    private ResultWindow? resultWindow;
    private CancellationTokenSource? pendingSelection;
    private TargetSelection? active;
    private PointerGesture? down;
    private PointerGesture? lastClick;
    private bool paused;

    private sealed record PointerGesture(Native.Point Point, nint Window, uint Time);
    private sealed record TargetSelection(nint Window, nint Focus, Selection Selection, Native.Point Pointer);

    [STAThread]
    private static void Main(string[] args)
    {
        using var singleInstance = new Mutex(true, @"Local\PopMiMi.Desktop", out bool firstInstance);
        if (!firstInstance)
        {
            if (Array.Exists(args, argument => argument == StartupRegistry.Argument))
                return;

            try
            {
                using var existing = EventWaitHandle.OpenExisting(ActivationEventName);
                existing.Set();
            }
            catch
            {
            }
            return;
        }

        try
        {
            new App { ShutdownMode = ShutdownMode.OnExplicitShutdown }.Run();
        }
        finally
        {
            singleInstance.ReleaseMutex();
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppUpdates.CleanPreviousDownloads(Path.GetTempPath());
        (settings, settingsNotice) = SettingsStore.Load();
        Theme.Initialize(settings.Theme);

        toolbar = new ToolbarWindow(CopySelection, PasteSelection, OpenResult);
        toolbar.SetActions(settings.Actions);
        CreateTray();
        Theme.Changed += ApplyTrayTheme;
        StartActivationListener();

        try
        {
            desktopEvents = new DesktopEvents(Dispatcher, OnMouse, Dismiss, OnForegroundChanged);
        }
        catch (Win32Exception)
        {
            Notify("Windows 未能启动划词监听。退出后重新打开 PopMiMi 可再试一次。");
        }

        if (Array.Exists(e.Args, argument => argument == ShowSettingsArgument) ||
            (!Array.Exists(e.Args, argument => argument == StartupRegistry.Argument) &&
             (settings.DefaultProfile?.Configured != true || settingsNotice is not null)))
            OpenSettings();
    }

    private void StartActivationListener()
    {
        try
        {
            activationSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ActivationEventName);
            activationLoopCts = new CancellationTokenSource();
            var token = activationLoopCts.Token;
            var signal = activationSignal;
            _ = Task.Run(() =>
            {
                WaitHandle[] handles = [signal, token.WaitHandle];
                while (!token.IsCancellationRequested)
                {
                    int index = WaitHandle.WaitAny(handles);
                    if (index != 0)
                        break;
                    _ = Dispatcher.InvokeAsync(OpenSettings);
                }
            }, token);
        }
        catch
        {
        }
    }

    private void CreateTray()
    {
        using var iconStream = typeof(App).Assembly.GetManifestResourceStream("PopMiMi.PopMiMi.ico");
        using var icon = iconStream is null ? null : new Drawing.Icon(iconStream);
        trayIcon = (Drawing.Icon)(icon ?? Drawing.SystemIcons.Application).Clone();

        trayMenu = new Forms.ContextMenuStrip
        {
            ShowImageMargin = false,
            Font = new Drawing.Font("Microsoft YaHei UI", 9.5f),
            Padding = new Forms.Padding(4, 4, 4, 4)
        };

        trayHeaderItem = new Forms.ToolStripMenuItem("PopMiMi")
        {
            Enabled = false,
            Padding = new Forms.Padding(8, 5, 12, 5)
        };
        trayMenu.Items.Add(trayHeaderItem);
        trayMenu.Items.Add(new Forms.ToolStripSeparator());

        var settingsItem = new Forms.ToolStripMenuItem("设置", null, (_, _) => OpenSettings())
        {
            Font = new Drawing.Font("Microsoft YaHei UI", 9.5f, Drawing.FontStyle.Bold),
            Padding = new Forms.Padding(8, 5, 12, 5)
        };
        trayMenu.Items.Add(settingsItem);

        pauseItem = new Forms.ToolStripMenuItem("暂停划词")
        {
            Padding = new Forms.Padding(8, 5, 12, 5)
        };
        pauseItem.Click += (_, _) =>
        {
            paused = !paused;
            pauseItem.Text = paused ? "恢复划词" : "暂停划词";
            UpdateTrayStatus();
            Dismiss();
        };
        trayMenu.Items.Add(pauseItem);

        trayMenu.Items.Add(new Forms.ToolStripSeparator());
        var exitItem = new Forms.ToolStripMenuItem("退出", null, (_, _) => ExitApp())
        {
            Padding = new Forms.Padding(8, 5, 12, 5)
        };
        trayMenu.Items.Add(exitItem);

        tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "PopMiMi", Visible = true, ContextMenuStrip = trayMenu };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
                OpenSettings();
        };

        ApplyTrayTheme();
        UpdateTrayStatus();
    }

    private void ApplyTrayTheme()
    {
        if (trayMenu is null)
            return;

        trayMenu.Renderer = new Ui.TrayMenuRenderer();
        trayMenu.BackColor = Ui.TrayMenuRenderer.ToDrawingColor(Theme.Current.SurfaceColor);
        trayMenu.ForeColor = Ui.TrayMenuRenderer.ToDrawingColor(Theme.Current.InkColor);
    }

    private void UpdateTrayStatus()
    {
        if (tray is null || trayHeaderItem is null)
            return;

        string statusSuffix = paused
            ? "已暂停"
            : (settings.DefaultProfile?.Configured == true ? settings.DefaultProfile.Name : "未配置模型");

        string headerText = $"PopMiMi · {statusSuffix}";
        trayHeaderItem.Text = headerText.Length > 34 ? headerText[..31] + "…" : headerText;
        tray.Text = headerText.Length > 63 ? headerText[..60] + "…" : headerText;
    }

    private void OpenSettings()
    {
        Dismiss();
        if (settingsWindow is not null)
        {
            if (settingsWindow.WindowState == WindowState.Minimized)
                settingsWindow.WindowState = WindowState.Normal;
            settingsWindow.Activate();
            return;
        }

        var window = new SettingsWindow(settings, chat, updated =>
        {
            settings = updated;
            toolbar.SetActions(settings.Actions);
            settingsNotice = null;
            UpdateTrayStatus();
        }, settingsNotice, ExitApp);
        settingsWindow = window;
        window.Closed += (_, _) => settingsWindow = null;
        window.Show();
        window.Activate();
    }

    private void OnMouse(int message, Native.MouseEvent mouse)
    {
        var point = mouse.Position;
        if (message == Native.LeftUp)
        {
            var gesture = down;
            down = null;
            if (gesture is not null && !paused)
                FinishGesture(gesture, point, mouse.Time);
            return;
        }

        if (toolbar.Contains(point))
        {
            down = null;
            return;
        }

        Dismiss();
        if (message == Native.LeftDown && !paused)
        {
            nint hit = Native.WindowFromPoint(point);
            nint window = Native.GetAncestor(hit, 2);
            if (window != 0 && Native.ProcessOf(window) != (uint)Environment.ProcessId)
                down = new(point, window, mouse.Time);
        }
    }

    private void FinishGesture(PointerGesture start, Native.Point point, uint time)
    {
        if (Native.GetForegroundWindow() != start.Window)
        {
            lastClick = null;
            return;
        }

        bool drag = Math.Abs(point.X - start.Point.X) >= Native.GetSystemMetrics(68) ||
            Math.Abs(point.Y - start.Point.Y) >= Native.GetSystemMetrics(69);
        var previous = lastClick;
        bool doubleClick = !drag && previous is not null && previous.Window == start.Window &&
            unchecked(start.Time - previous.Time) <= Native.GetDoubleClickTime() &&
            Math.Abs(point.X - previous.Point.X) <= Math.Max(2, Native.GetSystemMetrics(36) / 2) &&
            Math.Abs(point.Y - previous.Point.Y) <= Math.Max(2, Native.GetSystemMetrics(37) / 2);
        lastClick = drag ? null : new(point, start.Window, time);
        if (drag || doubleClick)
            Probe(start.Window, point);
    }

    private async void Probe(nint window, Native.Point point)
    {
        pendingSelection?.Cancel();
        using var cancellation = new CancellationTokenSource();
        pendingSelection = cancellation;
        bool entered = false;
        try
        {
            uint clipboardSequence = settings.CompatibilityMode ? ClipboardExchange.Sequence : 0;
            await Task.Delay(80, cancellation.Token);
            await selectionGate.WaitAsync(cancellation.Token);
            entered = true;
            if (!StillCurrent(window, cancellation))
                return;

            nint focus = Native.FocusedWindow(window);
            var probe = await Task.Run(() => SelectionReader.Read(window, point), cancellation.Token);
            if (!StillCurrent(window, cancellation) || Native.FocusedWindow(window) != focus)
                return;

            var selection = probe.Selection;
            if (selection is null && settings.CompatibilityMode && probe.MayUseClipboard && focus != 0)
            {
                string? copied = await Task.Run(() => Native.ReadEditSelection(focus, point), cancellation.Token);
                copied ??= await ClipboardExchange.WaitForCopyAsync(toolbar.Handle, window, focus,
                    clipboardSequence, cancellation.Token);
                if (!string.IsNullOrWhiteSpace(copied))
                    selection = new Selection(copied, probe.Editable, null);
            }

            if (selection is null || !StillCurrent(window, cancellation) || Native.FocusedWindow(window) != focus)
                return;
            active = new TargetSelection(window, focus, selection, point);
            toolbar.Present(point, selection);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            if (entered)
                selectionGate.Release();
            if (pendingSelection == cancellation)
                pendingSelection = null;
        }
    }

    private bool StillCurrent(nint window, CancellationTokenSource cancellation) =>
        !paused && !cancellation.IsCancellationRequested && Native.GetForegroundWindow() == window;

    private void OnForegroundChanged()
    {
        nint foreground = Native.GetForegroundWindow();
        if (active is { } selection && selection.Window != foreground)
            Dismiss();
        if (lastClick is { } previous && previous.Window != foreground)
            lastClick = null;
    }

    private void Dismiss()
    {
        pendingSelection?.Cancel();
        toolbar.CancelFeedback();
        active = null;
        down = null;
        if (toolbar.IsVisible)
            toolbar.Hide();
    }

    private TargetSelection? TakeTarget(bool dismiss = true)
    {
        var target = active;
        if (dismiss)
            Dismiss();
        return target is not null && Native.GetForegroundWindow() == target.Window &&
            Native.FocusedWindow(target.Window) == target.Focus
            ? target
            : null;
    }

    private async void CopySelection()
    {
        var target = TakeTarget(dismiss: false);
        if (target is null)
        {
            Dismiss();
            return;
        }

        bool copied = await ClipboardExchange.WriteTextAsync(toolbar.Handle, target.Selection.Text);
        if (!ReferenceEquals(active, target))
            return;
        if (!copied)
        {
            Dismiss();
            Notify("剪贴板正忙，请重新划词后再试。");
            return;
        }

        if (await toolbar.ShowCopiedFeedbackAsync() && ReferenceEquals(active, target))
            Dismiss();
    }

    private void PasteSelection()
    {
        var target = TakeTarget();
        if (target is { Selection.Editable: true } && !Native.SendControlKey(0x56))
            Notify("无法粘贴到原窗口，请回到原应用粘贴。");
    }

    private void OpenResult(TextAction action)
    {
        var target = TakeTarget();
        if (target is null)
            return;

        resultWindow?.Close();
        var window = new ResultWindow(action, target.Selection.Text, chat, () => settings, OpenSettings, target.Pointer);
        resultWindow = window;
        window.Closed += (_, _) => resultWindow = null;
        window.Show();
        window.Activate();
    }

    private void Notify(string message) =>
        tray.ShowBalloonTip(2500, "PopMiMi", message, Forms.ToolTipIcon.Info);

    private void ExitApp()
    {
        paused = true;
        Dismiss();
        if (!Dispatcher.HasShutdownStarted)
            Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        pendingSelection?.Cancel();
        activationLoopCts?.Cancel();
        activationLoopCts?.Dispose();
        activationSignal?.Dispose();
        Theme.Changed -= ApplyTrayTheme;
        Theme.Cleanup();
        desktopEvents?.Dispose();
        if (tray is not null)
        {
            tray.Visible = false;
            tray.Dispose();
        }
        trayMenu?.Dispose();
        trayIcon?.Dispose();
        base.OnExit(e);
    }
}
