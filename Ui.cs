using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using WpfApplication = System.Windows.Application;
using WpfButton = System.Windows.Controls.Button;
using WpfControl = System.Windows.Controls.Control;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace PopMiMi;

internal enum ButtonKind
{
    Primary,
    Secondary,
    Ghost,
    Toolbar,
    Chip,
    ChipSelected
}

internal static class Ui
{
    internal static readonly WpfFontFamily AppFont = new("Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI");

    internal static TextBlock Text(string value, double size = 14, bool strong = false, string brushKey = "Brush.Ink")
    {
        var block = new TextBlock
        {
            Text = value,
            FontSize = size,
            FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = size * 1.48
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return block;
    }

    internal static WpfButton Button(string label, Action action, ButtonKind kind = ButtonKind.Secondary,
        Geometry? icon = null, bool focusable = true)
    {
        var button = new WpfButton
        {
            Content = BuildButtonContent(label, icon, kind == ButtonKind.Toolbar ? 13 : 14),
            Focusable = focusable
        };
        ApplyButtonKind(button, kind);
        button.Click += (_, _) => action();
        return button;
    }

    internal static void ShowChoices(WpfButton owner, IEnumerable<(string Label, Action Select, bool Selected)> choices)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = owner,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            FontFamily = AppFont,
            FontSize = 13
        };
        menu.SetResourceReference(WpfControl.BackgroundProperty, "Brush.Surface");
        menu.SetResourceReference(WpfControl.ForegroundProperty, "Brush.Ink");
        foreach (var (label, select, selected) in choices)
        {
            var item = new MenuItem
            {
                Header = new TextBlock { Text = label },
                IsCheckable = true,
                IsChecked = selected,
                StaysOpenOnClick = false
            };
            item.Click += (_, _) => select();
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    internal static void SetButtonContent(WpfButton button, string label, Geometry? icon = null,
        double iconSize = 13.5, string? iconBrushKey = null, string? textBrushKey = null)
    {
        button.Content = BuildButtonContent(label, icon, iconSize, iconBrushKey, textBrushKey);
    }

    internal static void TrimButtonLabel(WpfButton button)
    {
        if (button.Content is Panel { Children.Count: > 1 } panel && panel.Children[1] is TextBlock label)
        {
            // Horizontal StackPanel measures its children without a width limit.
            var icon = panel.Children[0];
            panel.Children.Clear();
            var content = new DockPanel();
            DockPanel.SetDock(icon, Dock.Left);
            content.Children.Add(icon);
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            content.Children.Add(label);
            button.Content = content;
        }
    }

    internal static void ApplyButtonKind(WpfButton button, ButtonKind kind)
    {
        string styleKey = kind switch
        {
            ButtonKind.Primary => "PopButton.Primary",
            ButtonKind.Secondary => "PopButton.Secondary",
            ButtonKind.Ghost => "PopButton.Ghost",
            ButtonKind.Toolbar => "PopButton.Toolbar",
            ButtonKind.Chip => "PopButton.Chip",
            ButtonKind.ChipSelected => "PopButton.ChipSelected",
            _ => "PopButton.Secondary"
        };
        button.SetResourceReference(FrameworkElement.StyleProperty, styleKey);
    }

    internal static WpfButton IconButton(Geometry icon, string tooltip, Action action, bool focusable = true, double size = 14)
    {
        var button = new WpfButton
        {
            Content = CreateBoundIcon(icon, size),
            ToolTip = tooltip,
            Padding = new Thickness(7),
            MinWidth = 30,
            MinHeight = 30,
            Focusable = focusable
        };
        ApplyButtonKind(button, ButtonKind.Ghost);
        button.Click += (_, _) => action();
        return button;
    }

    private static object BuildButtonContent(string label, Geometry? icon, double iconSize,
        string? iconBrushKey = null, string? textBrushKey = null)
    {
        var text = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (textBrushKey is not null)
            text.SetResourceReference(TextBlock.ForegroundProperty, textBrushKey);

        if (icon is null)
            return text;

        var panel = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        var iconView = iconBrushKey is not null
            ? Icons.Create(icon, iconSize, iconBrushKey)
            : CreateBoundIcon(icon, iconSize);
        if (iconView is FrameworkElement element)
            element.Margin = new Thickness(0, 0, 5.5, 0);
        panel.Children.Add(iconView);
        panel.Children.Add(text);
        return panel;
    }

    private static UIElement CreateBoundIcon(Geometry geometry, double size)
    {
        var path = new System.Windows.Shapes.Path
        {
            Data = geometry,
            StrokeThickness = 1.55,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            SnapsToDevicePixels = false
        };
        path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new Binding(nameof(WpfControl.Foreground))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(WpfButton), 1)
        });

        var canvas = new Canvas { Width = 16, Height = 16 };
        canvas.Children.Add(path);

        return new Viewbox
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Child = canvas,
            IsHitTestVisible = false
        };
    }

    internal static Border Card(UIElement child, bool alt = false, Thickness? padding = null)
    {
        var border = new Border
        {
            Child = child,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = padding ?? new Thickness(16, 14, 16, 14)
        };
        border.SetResourceReference(Border.BackgroundProperty, alt ? "Brush.SurfaceAlt" : "Brush.Surface");
        border.SetResourceReference(Border.BorderBrushProperty, "Brush.Line");
        return border;
    }

    internal static Border Divider(Thickness? margin = null)
    {
        var border = new Border
        {
            Height = 1,
            Margin = margin ?? new Thickness(0, 12, 0, 12)
        };
        border.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
        return border;
    }

    internal static WpfTextBox StyledTextBox(string? initialText = null)
    {
        var box = new WpfTextBox();
        if (initialText is not null)
            box.Text = initialText;
        box.SetResourceReference(FrameworkElement.StyleProperty, "PopTextBox");
        return box;
    }

    internal static Grid FieldWithPlaceholder(WpfTextBox box, string placeholder)
    {
        var hint = new TextBlock
        {
            Text = placeholder,
            FontSize = 13.5,
            Margin = new Thickness(11, 0, 11, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Subtle");

        void Sync() => hint.Visibility = string.IsNullOrEmpty(box.Text) ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) => Sync();
        Sync();

        var grid = new Grid();
        grid.Children.Add(box);
        grid.Children.Add(hint);
        return grid;
    }

    internal static void Setup(Window window, string title, double width, double height)
    {
        window.Title = title;
        window.Width = width;
        window.Height = height;
        window.Icon = Theme.AppIcon;
        window.FontFamily = AppFont;
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.UseLayoutRounding = true;
        window.SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(window, TextRenderingMode.ClearType);
        window.ShowInTaskbar = true;

        window.SetResourceReference(WpfControl.BackgroundProperty, "Brush.Canvas");
        window.SetResourceReference(WpfControl.ForegroundProperty, "Brush.Ink");

        void ApplyChrome() => Theme.ApplyChrome(window);
        window.SourceInitialized += (_, _) => ApplyChrome();
        Theme.Changed += ApplyChrome;
        window.Closed += (_, _) => Theme.Changed -= ApplyChrome;
    }

    internal sealed class SecretInput : Grid
    {
        private readonly PasswordBox passwordBox = new();
        private readonly WpfTextBox plainBox = new();
        private readonly TextBlock hint;
        private readonly WpfButton toggle;
        private bool syncing;
        private bool revealed;

        internal event Action? Changed;

        internal SecretInput(string placeholder)
        {
            passwordBox.SetResourceReference(FrameworkElement.StyleProperty, "PopPasswordBox");
            passwordBox.Padding = new Thickness(10, 7, 36, 7);

            plainBox.SetResourceReference(FrameworkElement.StyleProperty, "PopTextBox");
            plainBox.Padding = new Thickness(10, 7, 36, 7);
            plainBox.Visibility = Visibility.Collapsed;

            hint = new TextBlock
            {
                Text = placeholder,
                FontSize = 13.5,
                Margin = new Thickness(11, 0, 38, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Subtle");

            toggle = new WpfButton
            {
                Content = CreateBoundIcon(Icons.Eye, 14),
                ToolTip = "显示密钥",
                Padding = new Thickness(6),
                MinWidth = 28,
                MinHeight = 28,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
                Focusable = false
            };
            ApplyButtonKind(toggle, ButtonKind.Ghost);
            toggle.Click += (_, _) => ToggleReveal();

            passwordBox.PasswordChanged += (_, _) =>
            {
                if (syncing)
                    return;
                syncing = true;
                plainBox.Text = passwordBox.Password;
                syncing = false;
                UpdateHint();
                Changed?.Invoke();
            };

            plainBox.TextChanged += (_, _) =>
            {
                if (syncing)
                    return;
                syncing = true;
                passwordBox.Password = plainBox.Text;
                syncing = false;
                UpdateHint();
                Changed?.Invoke();
            };

            Children.Add(passwordBox);
            Children.Add(plainBox);
            Children.Add(hint);
            Children.Add(toggle);
        }

        internal string Secret
        {
            get => revealed ? plainBox.Text : passwordBox.Password;
            set
            {
                syncing = true;
                passwordBox.Password = value;
                plainBox.Text = value;
                syncing = false;
                UpdateHint();
            }
        }

        internal UIElement InputTarget => revealed ? plainBox : passwordBox;

        internal void Clear() => Secret = "";

        internal void FocusInput()
        {
            if (revealed)
                plainBox.Focus();
            else
                passwordBox.Focus();
        }

        private void ToggleReveal()
        {
            revealed = !revealed;
            if (revealed)
            {
                plainBox.Text = passwordBox.Password;
                passwordBox.Visibility = Visibility.Collapsed;
                plainBox.Visibility = Visibility.Visible;
                plainBox.CaretIndex = plainBox.Text.Length;
                plainBox.Focus();
                toggle.Content = CreateBoundIcon(Icons.EyeOff, 14);
                toggle.ToolTip = "隐藏密钥";
            }
            else
            {
                passwordBox.Password = plainBox.Text;
                plainBox.Visibility = Visibility.Collapsed;
                passwordBox.Visibility = Visibility.Visible;
                passwordBox.Focus();
                toggle.Content = CreateBoundIcon(Icons.Eye, 14);
                toggle.ToolTip = "显示密钥";
            }
        }

        private void UpdateHint() =>
            hint.Visibility = string.IsNullOrEmpty(Secret) ? Visibility.Visible : Visibility.Collapsed;
    }

    internal sealed class TrayMenuRenderer : Forms.ToolStripProfessionalRenderer
    {
        internal TrayMenuRenderer() : base(new TrayColorTable())
        {
            RoundedEdges = true;
        }

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            var palette = Theme.Current;
            e.TextColor = e.Item.Enabled
                ? ToDrawingColor(palette.InkColor)
                : ToDrawingColor(palette.MutedColor);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            var line = ToDrawingColor(Theme.Current.LineColor);
            using var pen = new Drawing.Pen(line, 1);
            int y = e.Item.Height / 2;
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
        {
            var border = ToDrawingColor(Theme.Current.LineStrongColor);
            using var pen = new Drawing.Pen(border, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        internal static Drawing.Color ToDrawingColor(System.Windows.Media.Color color) =>
            Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);

        private sealed class TrayColorTable : Forms.ProfessionalColorTable
        {
            public override Drawing.Color ToolStripDropDownBackground => ToDrawingColor(Theme.Current.SurfaceColor);
            public override Drawing.Color MenuBorder => ToDrawingColor(Theme.Current.LineStrongColor);
            public override Drawing.Color MenuItemBorder => ToDrawingColor(Theme.Current.SurfaceHoverColor);
            public override Drawing.Color MenuItemSelected => ToDrawingColor(Theme.Current.SurfaceHoverColor);
            public override Drawing.Color MenuItemSelectedGradientBegin => ToDrawingColor(Theme.Current.SurfaceHoverColor);
            public override Drawing.Color MenuItemSelectedGradientEnd => ToDrawingColor(Theme.Current.SurfaceHoverColor);
            public override Drawing.Color ImageMarginGradientBegin => ToDrawingColor(Theme.Current.SurfaceColor);
            public override Drawing.Color ImageMarginGradientMiddle => ToDrawingColor(Theme.Current.SurfaceColor);
            public override Drawing.Color ImageMarginGradientEnd => ToDrawingColor(Theme.Current.SurfaceColor);
            public override Drawing.Color SeparatorDark => ToDrawingColor(Theme.Current.LineColor);
            public override Drawing.Color SeparatorLight => ToDrawingColor(Theme.Current.LineColor);
        }
    }
}
