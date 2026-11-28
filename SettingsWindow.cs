using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using AppTheme = PopMiMi.ThemeMode;
using WpfButton = System.Windows.Controls.Button;
using WpfCheckBox = System.Windows.Controls.CheckBox;
using WpfTextBox = System.Windows.Controls.TextBox;
using WpfOrientation = System.Windows.Controls.Orientation;

namespace PopMiMi;

internal sealed partial class SettingsWindow : Window
{
    private enum Page { Models, Actions, General }
    private enum Banner { Info, Success, Error }

    private readonly AppSettings original;
    private readonly ChatClient chat;
    private readonly Action<AppSettings> saved;
    private readonly Dictionary<Page, WpfButton> navigation = new();
    private readonly ContentControl pageContent = new();
    private readonly TextBlock heading = Ui.Text("", 24, true);
    private readonly TextBlock description = Ui.Text("", 13, false, "Brush.Muted");
    private readonly TextBlock status = Ui.Text("", 12);
    private readonly Border statusBanner;
    private readonly FrameworkElement modelPage;
    private readonly FrameworkElement actionPage;
    private readonly FrameworkElement generalPage;
    private readonly WpfCheckBox startup = Toggle(false);
    private readonly WpfCheckBox compatibility;
    private AppTheme selectedTheme;
    private bool committed;
    private Page page;

    internal SettingsWindow(AppSettings settings, ChatClient chat, Action<AppSettings> saved, string? notice, Action exitApp)
    {
        original = settings;
        this.chat = chat;
        this.saved = saved;
        selectedTheme = settings.Theme;
        compatibility = Toggle(settings.CompatibilityMode);

        Ui.Setup(this, "PopMiMi 设置", 900, 695);
        MinWidth = 750;
        MinHeight = 520;

        var shell = new Grid();
        shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(164) });
        shell.ColumnDefinitions.Add(new ColumnDefinition());
        var rail = new StackPanel { Margin = new Thickness(13, 24, 13, 12) };
        var brand = Ui.Text("PopMiMi", 20, true);
        brand.Margin = new Thickness(10, 0, 0, 20);
        rail.Children.Add(brand);
        AddNavigation(rail, Page.Models, "模型服务", Icons.Model);
        AddNavigation(rail, Page.Actions, "划词动作", Icons.Sparkle);
        AddNavigation(rail, Page.General, "通用", Icons.Settings);
        var railBackground = new Border { Child = rail, BorderThickness = new Thickness(0, 0, 1, 0) };
        railBackground.SetResourceReference(Border.BackgroundProperty, "Brush.Surface");
        railBackground.SetResourceReference(Border.BorderBrushProperty, "Brush.Line");
        shell.Children.Add(railBackground);

        var main = new DockPanel { Margin = new Thickness(22, 18, 22, 16) };
        Grid.SetColumn(main, 1);
        shell.Children.Add(main);
        var pageHeader = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        pageHeader.Children.Add(heading);
        pageHeader.Children.Add(description);
        DockPanel.SetDock(pageHeader, Dock.Top);
        main.Children.Add(pageHeader);

        var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        statusBanner = Ui.Card(status, alt: true, padding: new Thickness(10, 6, 10, 6));
        statusBanner.Visibility = Visibility.Collapsed;
        statusBanner.Margin = new Thickness(0, 0, 0, 8);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        footer.Children.Add(statusBanner);

        var buttons = new StackPanel { Orientation = WpfOrientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(Ui.Button("取消", Close, ButtonKind.Ghost));
        var save = Ui.Button("保存设置", Save, ButtonKind.Primary, Icons.Check);
        save.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(save);
        footer.Children.Add(buttons);
        main.Children.Add(footer);
        main.Children.Add(pageContent);
        Content = shell;

        defaultProfileId = settings.DefaultProfileId;
        profiles.AddRange(settings.Profiles.Select(ProfileDraft.FromProfile));
        actions.AddRange(settings.Actions);
        modelPage = BuildModelPage();
        actionPage = BuildActionPage();
        generalPage = BuildGeneralPage(exitApp);
        Show(Page.Models);
        if (notice is not null)
            Report(notice, Banner.Error);

        Closed += (_, _) =>
        {
            StopConnectionTest();
            if (!committed && Theme.Mode != original.Theme)
                Theme.Apply(original.Theme);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Save();
                e.Handled = true;
            }
        };
    }

    private void AddNavigation(Panel rail, Page destination, string label, System.Windows.Media.Geometry icon)
    {
        var button = Ui.Button(label, () => Show(destination), ButtonKind.Ghost, icon);
        button.MinHeight = 38;
        button.Margin = new Thickness(0, 0, 0, 7);
        rail.Children.Add(button);
        navigation[destination] = button;
    }

    private void Show(Page destination)
    {
        if (page != destination)
        {
            StopConnectionTest();
            ClearReport();
        }
        CaptureCurrentPage();
        if (destination == Page.Actions)
            LoadActionEditor();
        page = destination;
        pageContent.Content = page switch
        {
            Page.Models => modelPage,
            Page.Actions => actionPage,
            _ => generalPage
        };
        (heading.Text, description.Text) = page switch
        {
            Page.Models => ("模型服务", "添加厂商或本地模型，选择划词动作默认使用的服务。"),
            Page.Actions => ("划词动作", "启用、排序或编辑动作。启用的动作会显示在划词工具栏。"),
            _ => ("通用", "管理开机自动启动、划词兼容模式、外观和软件更新。")
        };
        foreach (var entry in navigation)
            Ui.ApplyButtonKind(entry.Value, entry.Key == page ? ButtonKind.ChipSelected : ButtonKind.Ghost);
    }

    private FrameworkElement BuildGeneralPage(Action exitApp)
    {
        var body = new StackPanel();
        var options = new StackPanel();
        options.Children.Add(Ui.Text("启动与划词", 15, true));
        var startupRow = ToggleRow("开机自动启动", "登录当前 Windows 账号时启动，并驻留在系统托盘。", startup);
        startupRow.Margin = new Thickness(0, 12, 0, 0);
        options.Children.Add(startupRow);
        try
        {
            startup.IsChecked = StartupRegistry.ReadCommand() is not null;
        }
        catch (Exception error) when (StartupRegistry.IsRegistryError(error))
        {
            startup.IsEnabled = false;
            var message = Ui.Text("Windows 未允许读取启动项。", 12, false, "Brush.Error");
            message.Margin = new Thickness(0, 6, 0, 0);
            options.Children.Add(message);
        }

        options.Children.Add(Ui.Divider());
        options.Children.Add(ToggleRow("划词兼容模式", "部分应用无法直接读取选区。划词后 5 秒内按 Ctrl+C，可用复制的文字打开工具栏。", compatibility));
        body.Children.Add(Ui.Card(options));

        var appearance = new StackPanel();
        appearance.Children.Add(Ui.Text("外观主题", 15, true));
        var chips = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        var choices = new Dictionary<AppTheme, WpfButton>();
        foreach (var (mode, label) in new[] { (AppTheme.System, "跟随系统"), (AppTheme.Light, "浅色"), (AppTheme.Dark, "深色") })
        {
            var option = Ui.Button(label, () =>
            {
                selectedTheme = mode;
                Theme.Apply(mode);
                foreach (var entry in choices)
                    Ui.ApplyButtonKind(entry.Value, entry.Key == mode ? ButtonKind.ChipSelected : ButtonKind.Chip);
            }, mode == selectedTheme ? ButtonKind.ChipSelected : ButtonKind.Chip);
            option.Margin = new Thickness(0, 0, 6, 4);
            choices.Add(mode, option);
            chips.Children.Add(option);
        }
        appearance.Children.Add(chips);
        var appearanceCard = Ui.Card(appearance);
        appearanceCard.Margin = new Thickness(0, 12, 0, 0);
        body.Children.Add(appearanceCard);
        body.Children.Add(BuildUpdateCard(exitApp));
        return Scroll(body);
    }

    private void CaptureCurrentPage()
    {
        if (page == Page.Models)
            CaptureProfile();
        if (page == Page.Actions)
            CaptureAction();
    }

    private void Save()
    {
        CaptureCurrentPage();
        var prepared = new List<ModelProfile>();
        for (int i = 0; i < profiles.Count; i++)
        {
            try
            {
                prepared.Add(ReadProfile(i, requireConnection: false));
            }
            catch (InvalidOperationException error)
            {
                Show(Page.Models);
                SelectProfile(i);
                Report(error.Message, Banner.Error);
                return;
            }
        }

        int unnamed = actions.FindIndex(action => action.Name.Length == 0);
        if (unnamed >= 0)
        {
            Show(Page.Actions);
            SelectAction(unnamed);
            Report("请填写动作名称。", Banner.Error);
            return;
        }

        var settings = new AppSettings(prepared.ToArray(), defaultProfileId, actions.ToArray(),
            compatibility.IsChecked == true, selectedTheme);

        string? previousCommand = null;
        bool wroteStartup = false;
        try
        {
            if (startup.IsEnabled)
            {
                previousCommand = StartupRegistry.ReadCommand();
                string? command = startup.IsChecked == true ? StartupRegistry.CommandForCurrentApp() : null;
                if (!string.Equals(previousCommand, command, StringComparison.OrdinalIgnoreCase))
                {
                    StartupRegistry.WriteCommand(command);
                    wroteStartup = true;
                }
            }
        }
        catch (Exception error) when (StartupRegistry.IsRegistryError(error) || error is InvalidOperationException)
        {
            Show(Page.General);
            Report(error is InvalidOperationException ? error.Message : "Windows 未能更改当前用户的启动项。", Banner.Error);
            return;
        }

        try
        {
            SettingsStore.Save(settings);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            string message = "无法写入本地设置，请检查目录权限或磁盘空间。";
            if (wroteStartup)
            {
                try { StartupRegistry.WriteCommand(previousCommand); }
                catch (Exception restoreError) when (StartupRegistry.IsRegistryError(restoreError))
                {
                    message += " 启动项已更改，请在「通用」中确认。";
                }
            }
            Report(message, Banner.Error);
            return;
        }

        committed = true;
        saved(settings);
        Close();
    }

    private void Report(string text, Banner kind)
    {
        status.Text = text;
        status.SetResourceReference(TextBlock.ForegroundProperty, kind switch
        {
            Banner.Error => "Brush.Error",
            Banner.Success => "Brush.Success",
            _ => "Brush.Muted"
        });
        statusBanner.SetResourceReference(Border.BackgroundProperty, kind switch
        {
            Banner.Error => "Brush.ErrorSoft",
            Banner.Success => "Brush.SuccessSoft",
            _ => "Brush.SurfaceAlt"
        });
        statusBanner.Visibility = Visibility.Visible;
    }

    private void ClearReport() => statusBanner.Visibility = Visibility.Collapsed;

    private static WpfCheckBox Toggle(bool enabled)
    {
        var toggle = new WpfCheckBox { IsChecked = enabled, VerticalAlignment = VerticalAlignment.Center };
        toggle.SetResourceReference(FrameworkElement.StyleProperty, "PopToggleSwitch");
        return toggle;
    }

    private static DockPanel ToggleRow(string title, string subtitle, WpfCheckBox toggle)
    {
        var row = new DockPanel();
        DockPanel.SetDock(toggle, Dock.Right);
        var caption = Ui.Text(title, 13.5, true);
        AutomationProperties.SetLabeledBy(toggle, caption);
        row.Children.Add(toggle);
        var labels = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        labels.Children.Add(caption);
        labels.Children.Add(Ui.Text(subtitle, 12, false, "Brush.Muted"));
        row.Children.Add(labels);
        return row;
    }

    private static void AddField(Panel parent, string label, FrameworkElement field,
        string? help = null, UIElement? labelTarget = null)
    {
        var caption = Ui.Text(label, 13, true);
        caption.Margin = new Thickness(0, 10, 0, 4);
        parent.Children.Add(caption);
        AutomationProperties.SetLabeledBy(labelTarget ?? field, caption);
        parent.Children.Add(field);
        if (help is not null)
        {
            var note = Ui.Text(help, 12, false, "Brush.Muted");
            note.Margin = new Thickness(0, 4, 0, 0);
            parent.Children.Add(note);
        }
    }

    private static WpfTextBox PromptBox(int height)
    {
        var field = Ui.StyledTextBox();
        field.Height = height;
        field.AcceptsReturn = true;
        field.TextWrapping = TextWrapping.Wrap;
        field.VerticalContentAlignment = VerticalAlignment.Top;
        field.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        return field;
    }

    private static ScrollViewer Scroll(UIElement content) => new()
    {
        Content = content,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };

    private static ListBox ItemList(string name)
    {
        var list = new ListBox { BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent };
        list.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "PopSettings.ListItem");
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(list, name);
        return list;
    }

    private static ListBoxItem ListItem(string title, string detail)
    {
        var content = new StackPanel();
        var name = Ui.Text(title, 13, true);
        var subtitle = Ui.Text(detail, 11.5, false, "Brush.Muted");
        foreach (var text in new[] { name, subtitle })
        {
            text.TextWrapping = TextWrapping.NoWrap;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            content.Children.Add(text);
        }
        var item = new ListBoxItem { Content = content, ToolTip = title };
        AutomationProperties.SetName(item, $"{title}，{detail}");
        return item;
    }

    private static FrameworkElement SplitPage(ListBox list, WpfButton add, ContentControl detail)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new DockPanel();
        add.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(add, Dock.Bottom);
        left.Children.Add(add);
        left.Children.Add(list);
        grid.Children.Add(Ui.Card(left, padding: new Thickness(8)));

        var scroll = Scroll(detail);
        scroll.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(scroll, 1);
        grid.Children.Add(scroll);
        return grid;
    }
}
