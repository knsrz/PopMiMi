using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using WpfApplication = System.Windows.Application;
using WpfColor = System.Windows.Media.Color;
using WpfColorConverter = System.Windows.Media.ColorConverter;

namespace PopMiMi;

internal enum ThemeMode
{
    System = 0,
    Light = 1,
    Dark = 2
}

internal sealed record ThemePalette(
    WpfColor CanvasColor,
    WpfColor SurfaceColor,
    WpfColor SurfaceAltColor,
    WpfColor SurfaceHoverColor,
    WpfColor SurfacePressedColor,
    WpfColor ToolbarBgColor,
    WpfColor InkColor,
    WpfColor MutedColor,
    WpfColor SubtleColor,
    WpfColor LineColor,
    WpfColor LineStrongColor,
    WpfColor AccentColor,
    WpfColor AccentHoverColor,
    WpfColor AccentPressedColor,
    WpfColor AccentInkColor,
    WpfColor AccentSoftColor,
    WpfColor AccentTextColor,
    WpfColor SuccessColor,
    WpfColor SuccessSoftColor,
    WpfColor ErrorColor,
    WpfColor ErrorSoftColor,
    WpfColor ShadowColor,
    double ShadowOpacity);

internal static class Theme
{
    private static readonly ThemePalette LightPalette = new(
        CanvasColor: Hex("#F5F6FA"),
        SurfaceColor: Hex("#FFFFFF"),
        SurfaceAltColor: Hex("#EFF1F7"),
        SurfaceHoverColor: Hex("#E8ECF7"),
        SurfacePressedColor: Hex("#DCE2F3"),
        ToolbarBgColor: Hex("#FAFBFE"),
        InkColor: Hex("#1A1F36"),
        MutedColor: Hex("#5D6882"),
        SubtleColor: Hex("#8B95AC"),
        LineColor: Hex("#E1E5EF"),
        LineStrongColor: Hex("#C9D0E2"),
        AccentColor: Hex("#4355B9"),
        AccentHoverColor: Hex("#3748A5"),
        AccentPressedColor: Hex("#2C3B8D"),
        AccentInkColor: Hex("#FFFFFF"),
        AccentSoftColor: Hex("#EBEEFC"),
        AccentTextColor: Hex("#3646A0"),
        SuccessColor: Hex("#1C7C4D"),
        SuccessSoftColor: Hex("#E6F6EE"),
        ErrorColor: Hex("#C4314B"),
        ErrorSoftColor: Hex("#FDECEF"),
        ShadowColor: Hex("#101828"),
        ShadowOpacity: 0.16);

    private static readonly ThemePalette DarkPalette = new(
        CanvasColor: Hex("#151822"),
        SurfaceColor: Hex("#1E2130"),
        SurfaceAltColor: Hex("#25293B"),
        SurfaceHoverColor: Hex("#2D334A"),
        SurfacePressedColor: Hex("#363D58"),
        ToolbarBgColor: Hex("#1F2333"),
        InkColor: Hex("#EEF1FA"),
        MutedColor: Hex("#9BA3BC"),
        SubtleColor: Hex("#6E7791"),
        LineColor: Hex("#2D3348"),
        LineStrongColor: Hex("#3E4663"),
        AccentColor: Hex("#6E82F7"),
        AccentHoverColor: Hex("#8194FA"),
        AccentPressedColor: Hex("#5A6EE5"),
        AccentInkColor: Hex("#FFFFFF"),
        AccentSoftColor: Hex("#272F52"),
        AccentTextColor: Hex("#A9B8FF"),
        SuccessColor: Hex("#4ADE80"),
        SuccessSoftColor: Hex("#173427"),
        ErrorColor: Hex("#F87171"),
        ErrorSoftColor: Hex("#3B1E27"),
        ShadowColor: Hex("#000000"),
        ShadowOpacity: 0.42);

    private static bool initialized;
    private static readonly Lazy<ImageSource?> LazyIcon = new(LoadAppIcon);

    internal static ThemeMode Mode { get; private set; }
    internal static bool IsDark { get; private set; }
    internal static ThemePalette Current { get; private set; } = LightPalette;
    internal static ImageSource? AppIcon => LazyIcon.Value;

    internal static event Action? Changed;

    internal static void Initialize(ThemeMode mode)
    {
        if (!initialized)
        {
            initialized = true;
            if (XamlReader.Parse(ResourceXaml) is ResourceDictionary styles)
                WpfApplication.Current.Resources.MergedDictionaries.Add(styles);

            SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
        }

        Apply(mode);
    }

    internal static void Cleanup()
    {
        if (!initialized)
            return;
        SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
        initialized = false;
    }

    internal static void Apply(ThemeMode mode)
    {
        Mode = mode;
        IsDark = mode switch
        {
            ThemeMode.Dark => true,
            ThemeMode.Light => false,
            _ => IsSystemDark()
        };
        Current = IsDark ? DarkPalette : LightPalette;

        var resources = WpfApplication.Current.Resources;
        SetBrush(resources, "Brush.Canvas", Current.CanvasColor);
        SetBrush(resources, "Brush.Surface", Current.SurfaceColor);
        SetBrush(resources, "Brush.SurfaceAlt", Current.SurfaceAltColor);
        SetBrush(resources, "Brush.SurfaceHover", Current.SurfaceHoverColor);
        SetBrush(resources, "Brush.SurfacePressed", Current.SurfacePressedColor);
        SetBrush(resources, "Brush.ToolbarBg", Current.ToolbarBgColor);
        SetBrush(resources, "Brush.Ink", Current.InkColor);
        SetBrush(resources, "Brush.Muted", Current.MutedColor);
        SetBrush(resources, "Brush.Subtle", Current.SubtleColor);
        SetBrush(resources, "Brush.Line", Current.LineColor);
        SetBrush(resources, "Brush.LineStrong", Current.LineStrongColor);
        SetBrush(resources, "Brush.Accent", Current.AccentColor);
        SetBrush(resources, "Brush.AccentHover", Current.AccentHoverColor);
        SetBrush(resources, "Brush.AccentPressed", Current.AccentPressedColor);
        SetBrush(resources, "Brush.AccentInk", Current.AccentInkColor);
        SetBrush(resources, "Brush.AccentSoft", Current.AccentSoftColor);
        SetBrush(resources, "Brush.AccentText", Current.AccentTextColor);
        SetBrush(resources, "Brush.Success", Current.SuccessColor);
        SetBrush(resources, "Brush.SuccessSoft", Current.SuccessSoftColor);
        SetBrush(resources, "Brush.Error", Current.ErrorColor);
        SetBrush(resources, "Brush.ErrorSoft", Current.ErrorSoftColor);

        Changed?.Invoke();
    }

    internal static void ApplyChrome(Window window)
    {
        nint hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != 0)
            Native.ApplyWindowChrome(hwnd, IsDark, Current.CanvasColor, Current.InkColor);
    }

    private static void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (Mode != ThemeMode.System || e.Category != UserPreferenceCategory.General)
            return;

        WpfApplication.Current?.Dispatcher.InvokeAsync(() => Apply(ThemeMode.System));
    }

    private static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
                return value == 0;
        }
        catch
        {
        }
        return false;
    }

    private static void SetBrush(ResourceDictionary resources, string key, WpfColor color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        resources[key] = brush;
    }

    private static WpfColor Hex(string value) => (WpfColor)WpfColorConverter.ConvertFromString(value);

    private static ImageSource? LoadAppIcon()
    {
        try
        {
            using var stream = typeof(Theme).Assembly.GetManifestResourceStream("PopMiMi.PopMiMi.ico");
            if (stream is null)
                return null;

            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            frame.Freeze();
            return frame;
        }
        catch
        {
            return null;
        }
    }

    private const string ResourceXaml = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">

    <ControlTemplate x:Key="VerticalScrollBar" TargetType="ScrollBar">
        <Grid Background="Transparent" Width="8">
            <Track x:Name="PART_Track" IsDirectionReversed="True">
                <Track.Thumb>
                    <Thumb>
                        <Thumb.Template>
                            <ControlTemplate TargetType="Thumb">
                                <Border x:Name="ThumbBar" Background="{DynamicResource Brush.LineStrong}" CornerRadius="3" Margin="1,2"/>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                        <Setter TargetName="ThumbBar" Property="Background" Value="{DynamicResource Brush.Muted}"/>
                                    </Trigger>
                                    <Trigger Property="IsDragging" Value="True">
                                        <Setter TargetName="ThumbBar" Property="Background" Value="{DynamicResource Brush.Accent}"/>
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Thumb.Template>
                    </Thumb>
                </Track.Thumb>
            </Track>
        </Grid>
    </ControlTemplate>

    <ControlTemplate x:Key="HorizontalScrollBar" TargetType="ScrollBar">
        <Grid Background="Transparent" Height="8">
            <Track x:Name="PART_Track" IsDirectionReversed="False">
                <Track.Thumb>
                    <Thumb>
                        <Thumb.Template>
                            <ControlTemplate TargetType="Thumb">
                                <Border x:Name="ThumbBar" Background="{DynamicResource Brush.LineStrong}" CornerRadius="3" Margin="2,1"/>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                        <Setter TargetName="ThumbBar" Property="Background" Value="{DynamicResource Brush.Muted}"/>
                                    </Trigger>
                                    <Trigger Property="IsDragging" Value="True">
                                        <Setter TargetName="ThumbBar" Property="Background" Value="{DynamicResource Brush.Accent}"/>
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Thumb.Template>
                    </Thumb>
                </Track.Thumb>
            </Track>
        </Grid>
    </ControlTemplate>

    <Style TargetType="ScrollBar">
        <Setter Property="SnapsToDevicePixels" Value="True"/>
        <Setter Property="OverridesDefaultStyle" Value="True"/>
        <Setter Property="Template" Value="{StaticResource VerticalScrollBar}"/>
        <Style.Triggers>
            <Trigger Property="Orientation" Value="Horizontal">
                <Setter Property="Template" Value="{StaticResource HorizontalScrollBar}"/>
            </Trigger>
        </Style.Triggers>
    </Style>

    <Style x:Key="PopButton.Primary" TargetType="Button">
        <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
        <Setter Property="Cursor" Value="Hand"/>
        <Setter Property="Foreground" Value="{DynamicResource Brush.AccentInk}"/>
        <Setter Property="FontSize" Value="13.5"/>
        <Setter Property="FontWeight" Value="SemiBold"/>
        <Setter Property="Padding" Value="16,7"/>
        <Setter Property="MinHeight" Value="34"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="Button">
                    <Border x:Name="Bd" Background="{DynamicResource Brush.Accent}" CornerRadius="8" Padding="{TemplateBinding Padding}">
                        <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True"/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.AccentHover}"/>
                        </Trigger>
                        <Trigger Property="IsPressed" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.AccentPressed}"/>
                        </Trigger>
                        <Trigger Property="IsEnabled" Value="False">
                            <Setter TargetName="Bd" Property="Opacity" Value="0.42"/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key="PopButton.Secondary" TargetType="Button">
        <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
        <Setter Property="Cursor" Value="Hand"/>
        <Setter Property="Foreground" Value="{DynamicResource Brush.Ink}"/>
        <Setter Property="FontSize" Value="13.5"/>
        <Setter Property="FontWeight" Value="SemiBold"/>
        <Setter Property="Padding" Value="14,7"/>
        <Setter Property="MinHeight" Value="34"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="Button">
                    <Border x:Name="Bd" Background="{DynamicResource Brush.SurfaceAlt}" BorderBrush="{DynamicResource Brush.Line}" BorderThickness="1" CornerRadius="8" Padding="{TemplateBinding Padding}">
                        <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True"/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.SurfaceHover}"/>
                            <Setter TargetName="Bd" Property="BorderBrush" Value="{DynamicResource Brush.LineStrong}"/>
                        </Trigger>
                        <Trigger Property="IsPressed" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.SurfacePressed}"/>
                        </Trigger>
                        <Trigger Property="IsEnabled" Value="False">
                            <Setter TargetName="Bd" Property="Opacity" Value="0.42"/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key="PopButton.Ghost" TargetType="Button">
        <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
        <Setter Property="Cursor" Value="Hand"/>
        <Setter Property="Foreground" Value="{DynamicResource Brush.Muted}"/>
        <Setter Property="FontSize" Value="13"/>
        <Setter Property="FontWeight" Value="Medium"/>
        <Setter Property="Padding" Value="8,5"/>
        <Setter Property="MinHeight" Value="28"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="Button">
                    <Border x:Name="Bd" Background="Transparent" CornerRadius="7" Padding="{TemplateBinding Padding}">
                        <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True"/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.SurfaceHover}"/>
                            <Setter Property="Foreground" Value="{DynamicResource Brush.Ink}"/>
                        </Trigger>
                        <Trigger Property="IsPressed" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.SurfacePressed}"/>
                        </Trigger>
                        <Trigger Property="IsEnabled" Value="False">
                            <Setter TargetName="Bd" Property="Opacity" Value="0.38"/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key="PopButton.Toolbar" TargetType="Button">
        <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
        <Setter Property="Focusable" Value="False"/>
        <Setter Property="Cursor" Value="Hand"/>
        <Setter Property="HorizontalContentAlignment" Value="Center"/>
        <Setter Property="Foreground" Value="{DynamicResource Brush.Ink}"/>
        <Setter Property="FontSize" Value="12.5"/>
        <Setter Property="FontWeight" Value="SemiBold"/>
        <Setter Property="Padding" Value="9,6"/>
        <Setter Property="MinHeight" Value="30"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="Button">
                    <Border x:Name="Bd" Background="Transparent" CornerRadius="7" Padding="{TemplateBinding Padding}">
                        <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center" RecognizesAccessKey="True"/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.AccentSoft}"/>
                            <Setter Property="Foreground" Value="{DynamicResource Brush.AccentText}"/>
                        </Trigger>
                        <Trigger Property="IsPressed" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.SurfacePressed}"/>
                        </Trigger>
                        <Trigger Property="IsEnabled" Value="False">
                            <Setter TargetName="Bd" Property="Opacity" Value="0.35"/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key="PopButton.Chip" TargetType="Button">
        <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
        <Setter Property="Cursor" Value="Hand"/>
        <Setter Property="Foreground" Value="{DynamicResource Brush.Muted}"/>
        <Setter Property="FontSize" Value="12.5"/>
        <Setter Property="FontWeight" Value="Medium"/>
        <Setter Property="Padding" Value="10,5"/>
        <Setter Property="MinHeight" Value="28"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="Button">
                    <Border x:Name="Bd" Background="{DynamicResource Brush.SurfaceAlt}" BorderBrush="{DynamicResource Brush.Line}" BorderThickness="1" CornerRadius="7" Padding="{TemplateBinding Padding}">
                        <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True"/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.SurfaceHover}"/>
                            <Setter TargetName="Bd" Property="BorderBrush" Value="{DynamicResource Brush.LineStrong}"/>
                            <Setter Property="Foreground" Value="{DynamicResource Brush.Ink}"/>
                        </Trigger>
                        <Trigger Property="IsPressed" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.SurfacePressed}"/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key="PopButton.ChipSelected" TargetType="Button">
        <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
        <Setter Property="Cursor" Value="Hand"/>
        <Setter Property="Foreground" Value="{DynamicResource Brush.AccentText}"/>
        <Setter Property="FontSize" Value="12.5"/>
        <Setter Property="FontWeight" Value="SemiBold"/>
        <Setter Property="Padding" Value="10,5"/>
        <Setter Property="MinHeight" Value="28"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="Button">
                    <Border x:Name="Bd" Background="{DynamicResource Brush.AccentSoft}" BorderBrush="{DynamicResource Brush.Accent}" BorderThickness="1" CornerRadius="7" Padding="{TemplateBinding Padding}">
                        <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True"/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Bd" Property="Opacity" Value="0.92"/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key="PopTextBox" TargetType="TextBox">
        <Setter Property="Foreground" Value="{DynamicResource Brush.Ink}"/>
        <Setter Property="CaretBrush" Value="{DynamicResource Brush.Ink}"/>
        <Setter Property="SelectionBrush" Value="{DynamicResource Brush.Accent}"/>
        <Setter Property="FontSize" Value="13.5"/>
        <Setter Property="Padding" Value="10,7"/>
        <Setter Property="MinHeight" Value="36"/>
        <Setter Property="VerticalContentAlignment" Value="Center"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="TextBox">
                    <Border x:Name="Bd" Background="{DynamicResource Brush.SurfaceAlt}" BorderBrush="{DynamicResource Brush.Line}" BorderThickness="1" CornerRadius="8" Padding="{TemplateBinding Padding}" SnapsToDevicePixels="True">
                        <ScrollViewer x:Name="PART_ContentHost" Focusable="False" HorizontalScrollBarVisibility="Hidden" VerticalScrollBarVisibility="{TemplateBinding VerticalScrollBarVisibility}" VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Bd" Property="BorderBrush" Value="{DynamicResource Brush.LineStrong}"/>
                        </Trigger>
                        <Trigger Property="IsKeyboardFocused" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.Surface}"/>
                            <Setter TargetName="Bd" Property="BorderBrush" Value="{DynamicResource Brush.Accent}"/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key="PopEditorTextBox" TargetType="TextBox">
        <Setter Property="Foreground" Value="{DynamicResource Brush.Ink}"/>
        <Setter Property="CaretBrush" Value="{DynamicResource Brush.Ink}"/>
        <Setter Property="SelectionBrush" Value="{DynamicResource Brush.Accent}"/>
        <Setter Property="Background" Value="Transparent"/>
        <Setter Property="BorderThickness" Value="0"/>
    </Style>

    <Style x:Key="PopPasswordBox" TargetType="PasswordBox">
        <Setter Property="Foreground" Value="{DynamicResource Brush.Ink}"/>
        <Setter Property="CaretBrush" Value="{DynamicResource Brush.Ink}"/>
        <Setter Property="SelectionBrush" Value="{DynamicResource Brush.Accent}"/>
        <Setter Property="FontSize" Value="13.5"/>
        <Setter Property="Padding" Value="10,7"/>
        <Setter Property="MinHeight" Value="36"/>
        <Setter Property="VerticalContentAlignment" Value="Center"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="PasswordBox">
                    <Border x:Name="Bd" Background="{DynamicResource Brush.SurfaceAlt}" BorderBrush="{DynamicResource Brush.Line}" BorderThickness="1" CornerRadius="8" Padding="{TemplateBinding Padding}" SnapsToDevicePixels="True">
                        <ScrollViewer x:Name="PART_ContentHost" Focusable="False" HorizontalScrollBarVisibility="Hidden" VerticalScrollBarVisibility="Hidden" VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Bd" Property="BorderBrush" Value="{DynamicResource Brush.LineStrong}"/>
                        </Trigger>
                        <Trigger Property="IsKeyboardFocused" Value="True">
                            <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Brush.Surface}"/>
                            <Setter TargetName="Bd" Property="BorderBrush" Value="{DynamicResource Brush.Accent}"/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key="PopSettings.ListItem" TargetType="ListBoxItem">
        <Setter Property="Padding" Value="9,7"/>
        <Setter Property="Margin" Value="0,1"/>
        <Setter Property="HorizontalContentAlignment" Value="Stretch"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="ListBoxItem">
                    <Border x:Name="Row" Background="Transparent" BorderBrush="Transparent" BorderThickness="1" CornerRadius="7" Padding="{TemplateBinding Padding}">
                        <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Row" Property="Background" Value="{DynamicResource Brush.SurfaceHover}"/>
                        </Trigger>
                        <Trigger Property="IsSelected" Value="True">
                            <Setter TargetName="Row" Property="Background" Value="{DynamicResource Brush.AccentSoft}"/>
                            <Setter TargetName="Row" Property="BorderBrush" Value="{DynamicResource Brush.Accent}"/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key="PopToggleSwitch" TargetType="CheckBox">
        <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
        <Setter Property="Cursor" Value="Hand"/>
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="CheckBox">
                    <Border x:Name="Track" Width="40" Height="20" CornerRadius="10" Background="{DynamicResource Brush.SurfaceAlt}" BorderBrush="{DynamicResource Brush.LineStrong}" BorderThickness="1" SnapsToDevicePixels="True">
                        <Ellipse x:Name="Thumb" Width="14" Height="14" HorizontalAlignment="Left" Margin="2,0,0,0" Fill="{DynamicResource Brush.Muted}"/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Track" Property="BorderBrush" Value="{DynamicResource Brush.Muted}"/>
                        </Trigger>
                        <Trigger Property="IsChecked" Value="True">
                            <Setter TargetName="Track" Property="Background" Value="{DynamicResource Brush.Accent}"/>
                            <Setter TargetName="Track" Property="BorderBrush" Value="{DynamicResource Brush.Accent}"/>
                            <Setter TargetName="Thumb" Property="HorizontalAlignment" Value="Right"/>
                            <Setter TargetName="Thumb" Property="Margin" Value="0,0,2,0"/>
                            <Setter TargetName="Thumb" Property="Fill" Value="{DynamicResource Brush.AccentInk}"/>
                        </Trigger>
                        <Trigger Property="IsEnabled" Value="False">
                            <Setter TargetName="Track" Property="Opacity" Value="0.45"/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

</ResourceDictionary>
""";
}
