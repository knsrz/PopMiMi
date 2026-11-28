using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using WpfButton = System.Windows.Controls.Button;
using WpfSize = System.Windows.Size;

namespace PopMiMi;

internal sealed class ToolbarWindow : Window
{
    private readonly Border root;
    private readonly DropShadowEffect shadow;
    private readonly TranslateTransform slide;
    private readonly WpfButton copyButton;
    private readonly WpfButton pasteButton;
    private readonly nint handle;
    private readonly Action<TextAction> onAction;
    private readonly StackPanel primaryActions = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel overflowActions = new();
    private readonly ScrollViewer overflow;
    private readonly Border divider;
    private readonly WpfButton more;
    private Native.Point lastPointer;
    private System.Windows.Rect? lastAnchor;
    private CancellationTokenSource? feedbackCts;

    internal ToolbarWindow(Action onCopy, Action onPaste, Action<TextAction> onAction)
    {
        this.onAction = onAction;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        SizeToContent = SizeToContent.WidthAndHeight;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        FontFamily = Ui.AppFont;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        Focusable = false;

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        copyButton = Ui.Button("复制", onCopy, ButtonKind.Toolbar, Icons.Copy, focusable: false);
        copyButton.ToolTip = "复制选中文本";
        Add(row, copyButton);

        pasteButton = Ui.Button("粘贴", onPaste, ButtonKind.Toolbar, Icons.Paste, focusable: false);
        Add(row, pasteButton);

        divider = new Border
        {
            Margin = new Thickness(5, 5, 5, 5),
            Width = 1,
            Height = 16
        };
        divider.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
        row.Children.Add(divider);

        row.Children.Add(primaryActions);
        more = Ui.Button("更多", ToggleOverflow, ButtonKind.Toolbar, Icons.ChevronDown, focusable: false);
        Add(row, more);

        overflow = new ScrollViewer
        {
            MaxHeight = 172,
            Content = overflowActions,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            Visibility = Visibility.Collapsed
        };
        var layout = new StackPanel();
        layout.Children.Add(row);
        layout.Children.Add(overflow);

        shadow = new DropShadowEffect
        {
            BlurRadius = 18,
            ShadowDepth = 4,
            Direction = 270
        };
        slide = new TranslateTransform();

        root = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(12, 8, 12, 16),
            Padding = new Thickness(6, 5, 6, 5),
            Child = layout,
            Effect = shadow,
            RenderTransform = slide
        };
        root.SetResourceReference(Border.BackgroundProperty, "Brush.ToolbarBg");
        root.SetResourceReference(Border.BorderBrushProperty, "Brush.Line");
        Content = root;

        ApplyTheme();
        Theme.Changed += ApplyTheme;
        Closed += (_, _) =>
        {
            Theme.Changed -= ApplyTheme;
            feedbackCts?.Cancel();
        };

        handle = new WindowInteropHelper(this).EnsureHandle();
        Native.MakeNonActivating(handle);
        HwndSource.FromHwnd(handle).AddHook(PreventMouseActivation);
    }

    internal nint Handle => handle;

    internal void SetActions(IReadOnlyList<TextAction> actions)
    {
        primaryActions.Children.Clear();
        overflowActions.Children.Clear();
        overflow.Visibility = Visibility.Collapsed;
        foreach (var action in actions)
        {
            if (!action.Enabled)
                continue;
            var button = Ui.Button(action.Name, () => onAction(action), ButtonKind.Toolbar, action.Icon, focusable: false);
            button.ToolTip = action.Name;
            Ui.TrimButtonLabel(button);
            if (primaryActions.Children.Count < 3)
            {
                button.MaxWidth = 113;
                Add(primaryActions, button);
            }
            else
            {
                button.HorizontalContentAlignment = HorizontalAlignment.Left;
                Add(overflowActions, button);
            }
        }
        divider.Visibility = primaryActions.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        more.Visibility = overflowActions.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ToggleOverflow()
    {
        bool expanded = overflow.Visibility != Visibility.Visible;
        overflow.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        Ui.SetButtonContent(more, "更多", expanded ? Icons.ChevronUp : Icons.ChevronDown);
        Reposition();
    }

    internal void Present(Native.Point pointer, Selection selection)
    {
        CancelFeedback();
        ResetCopyButton();
        lastPointer = pointer;
        lastAnchor = selection.Anchor;
        overflow.Visibility = Visibility.Collapsed;
        overflow.ScrollToTop();
        Ui.SetButtonContent(more, "更多", Icons.ChevronDown);

        bool canPaste = selection.Editable && ClipboardExchange.HasContents;
        pasteButton.IsEnabled = canPaste;
        pasteButton.ToolTip = !selection.Editable
            ? "当前区域不可编辑"
            : (!ClipboardExchange.HasContents ? "剪贴板为空" : "粘贴到当前位置");

        Reposition();
        bool wasVisible = IsVisible;
        if (!wasVisible)
            Show();
        Reposition();

        if (!wasVisible)
            AnimateIn();
    }

    private void Reposition()
    {
        root.Measure(new WpfSize(double.PositiveInfinity, double.PositiveInfinity));
        Native.PositionPopup(handle, lastPointer, lastAnchor, root.DesiredSize);
    }

    internal void CancelFeedback()
    {
        feedbackCts?.Cancel();
        feedbackCts = null;
    }

    internal async Task<bool> ShowCopiedFeedbackAsync()
    {
        CancelFeedback();
        var cts = new CancellationTokenSource();
        feedbackCts = cts;
        Ui.SetButtonContent(copyButton, "已复制", Icons.Check, 13, "Brush.Success", "Brush.Success");
        try
        {
            await Task.Delay(520, cts.Token);
            return !cts.IsCancellationRequested;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            if (feedbackCts == cts)
                feedbackCts = null;
            cts.Dispose();
        }
    }

    private void ResetCopyButton() =>
        Ui.SetButtonContent(copyButton, "复制", Icons.Copy, 13);

    private void ApplyTheme()
    {
        shadow.Color = Theme.Current.ShadowColor;
        shadow.Opacity = Theme.Current.ShadowOpacity;
    }

    private void AnimateIn()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)) { EasingFunction = ease };
        var move = new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease };
        root.BeginAnimation(OpacityProperty, fade);
        slide.BeginAnimation(TranslateTransform.YProperty, move);
    }

    internal bool Contains(Native.Point point) =>
        IsVisible && Native.GetWindowRect(handle, out var rect) && rect.Contains(point);

    private static void Add(StackPanel row, WpfButton button)
    {
        button.Margin = new Thickness(1, 0, 1, 0);
        row.Children.Add(button);
    }

    private static nint PreventMouseActivation(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != 0x0021)
            return 0;

        handled = true;
        return 3;
    }
}
