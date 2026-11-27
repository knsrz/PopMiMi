using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WpfTextBox = System.Windows.Controls.TextBox;
using WpfButton = System.Windows.Controls.Button;
using WpfOrientation = System.Windows.Controls.Orientation;

namespace PopMiMi;

internal sealed partial class SettingsWindow
{
    private sealed record ProfileDraft(ModelProfile Profile, string Temperature, string MaxTokens)
    {
        internal static ProfileDraft FromProfile(ModelProfile profile) => new(profile,
            profile.Temperature?.ToString(CultureInfo.InvariantCulture) ?? "",
            profile.MaxTokens?.ToString(CultureInfo.InvariantCulture) ?? "");

        internal ModelProfile ToProfile(bool requireConnection)
        {
            if (Profile.Name.Length == 0)
                throw new InvalidOperationException("请填写服务名称。");
            if (Profile.BaseAddress.Length > 0)
                _ = ChatClient.Endpoint(Profile.BaseAddress);
            if (requireConnection && !Profile.Configured)
                throw new InvalidOperationException("请填写 API 地址和模型 ID 后再测试连接。");

            double? temperature = null;
            if (Temperature.Length > 0)
            {
                if (!double.TryParse(Temperature, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) ||
                    value is < 0 or > 2)
                    throw new InvalidOperationException("温度请输入 0 到 2 之间的数字，或留空使用服务默认值。");
                temperature = value;
            }

            int? maxTokens = null;
            if (MaxTokens.Length > 0)
            {
                if (!int.TryParse(MaxTokens, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value <= 0)
                    throw new InvalidOperationException("最大输出 Token 数请输入正整数，或留空使用服务默认值。");
                maxTokens = value;
            }

            return Profile with { Temperature = temperature, MaxTokens = maxTokens };
        }
    }

    private readonly List<ProfileDraft> profiles = new();
    private readonly ListBox profileList = ItemList("已添加的模型服务");
    private readonly ContentControl profileDetail = new();
    private readonly WpfTextBox profileName = Ui.StyledTextBox();
    private readonly WpfTextBox profileAddress = Ui.StyledTextBox();
    private readonly WpfTextBox profileModel = Ui.StyledTextBox();
    private readonly WpfTextBox profileTemperature = Ui.StyledTextBox();
    private readonly WpfTextBox profileMaxTokens = Ui.StyledTextBox();
    private Ui.SecretInput? profileKey;
    private Guid? defaultProfileId;
    private int editingProfile = -1;
    private bool refreshingProfiles;
    private CancellationTokenSource? connectionTest;
    private WpfButton? connectionButton;
    private bool connectionReported;

    private FrameworkElement BuildModelPage()
    {
        profileList.SelectionChanged += (_, _) =>
        {
            if (!refreshingProfiles)
                SelectProfile(profileList.SelectedIndex);
        };
        var add = Ui.Button("添加服务", AddProfile, ButtonKind.Secondary, Icons.Add);
        RefreshProfileList(profiles.FindIndex(profile => profile.Profile.Id == defaultProfileId));
        return SplitPage(profileList, add, profileDetail);
    }

    private void AddProfile()
    {
        var preset = ChooseProvider();
        if (preset is null)
            return;

        CaptureProfile();
        var profile = ModelProfile.Create(preset);
        if (profiles.Any(item => item.Profile.Name == profile.Name))
        {
            string name = profile.Name;
            int suffix = 2;
            while (profiles.Any(item => item.Profile.Name == $"{name} {suffix}"))
                suffix++;
            profile = profile with { Name = $"{name} {suffix}" };
        }
        profiles.Add(ProfileDraft.FromProfile(profile));
        defaultProfileId ??= profile.Id;
        RefreshProfileList(profiles.Count - 1);
    }

    private ProviderPreset? ChooseProvider()
    {
        var picker = new Window { Owner = this, ResizeMode = ResizeMode.CanResizeWithGrip };
        Ui.Setup(picker, "添加模型服务", 570, 560);
        picker.ShowInTaskbar = false;
        picker.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        picker.MinWidth = 420;
        picker.MinHeight = 390;

        ProviderPreset? chosen = null;
        var layout = new DockPanel { Margin = new Thickness(20, 16, 20, 16) };
        var header = new StackPanel();
        header.Children.Add(Ui.Text("选择服务商", 21, true));
        var search = Ui.StyledTextBox();
        search.Margin = new Thickness(0, 12, 0, 12);
        AutomationProperties.SetName(search, "搜索服务商");
        header.Children.Add(Ui.FieldWithPlaceholder(search, "搜索服务商"));
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);

        var list = ItemList("可添加的服务商");
        var buttons = new StackPanel { Orientation = WpfOrientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Margin = new Thickness(0, 12, 0, 0);
        DockPanel.SetDock(buttons, Dock.Bottom);
        var cancel = Ui.Button("取消", picker.Close, ButtonKind.Ghost);
        cancel.IsCancel = true;
        buttons.Children.Add(cancel);
        void Confirm()
        {
            if (list.SelectedItem is ListBoxItem { Tag: ProviderPreset preset })
            {
                chosen = preset;
                picker.DialogResult = true;
            }
        }
        var accept = Ui.Button("添加", Confirm, ButtonKind.Primary, Icons.Add);
        accept.IsDefault = true;
        buttons.Children.Add(accept);
        layout.Children.Add(buttons);
        layout.Children.Add(Ui.Card(list, padding: new Thickness(5)));
        picker.Content = layout;

        void Filter()
        {
            list.Items.Clear();
            string query = search.Text.Trim();
            foreach (var preset in ProviderPreset.Catalog.Where(preset =>
                preset.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                preset.Id.Contains(query, StringComparison.OrdinalIgnoreCase)))
            {
                string detail = preset.Id == "custom" ? "自填 API 地址" :
                    preset.RequiresKey ? "云端 · 需要 API 密钥" : "本地 · 可不填 API 密钥";
                var item = ListItem(preset.Name, detail);
                item.Tag = preset;
                list.Items.Add(item);
            }
            list.SelectedIndex = list.Items.Count > 0 ? 0 : -1;
            accept.IsEnabled = list.SelectedItem is not null;
        }

        list.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(list, source) is ListBoxItem)
                Confirm();
        };
        search.TextChanged += (_, _) => Filter();
        Filter();
        picker.Loaded += (_, _) => search.Focus();
        picker.ShowDialog();
        return chosen;
    }

    private void RefreshProfileList(int index)
    {
        refreshingProfiles = true;
        profileList.Items.Clear();
        foreach (var draft in profiles)
            profileList.Items.Add(ProfileListItem(draft.Profile));
        profileList.SelectedIndex = index;
        refreshingProfiles = false;
        SelectProfile(index, capture: false);
    }

    private ListBoxItem ProfileListItem(ModelProfile profile)
    {
        string model = profile.Model.Length == 0 ? "未填写模型" : profile.Model;
        return ListItem(profile.Name.Length == 0 ? "未命名服务" : profile.Name,
            profile.Id == defaultProfileId ? $"默认 · {model}" : model);
    }

    private void CaptureProfile()
    {
        if (editingProfile < 0 || profileKey is null)
            return;

        var draft = profiles[editingProfile];
        var profile = draft.Profile with
        {
            Name = profileName.Text.Trim(),
            BaseAddress = profileAddress.Text.Trim(),
            Model = profileModel.Text.Trim(),
            ApiKey = profileKey.Secret.Trim()
        };
        profiles[editingProfile] = new(profile, profileTemperature.Text.Trim(), profileMaxTokens.Text.Trim());
        var item = (ListBoxItem)profileList.Items[editingProfile];
        var updated = ProfileListItem(profile);
        var content = updated.Content;
        updated.Content = null;
        item.Content = content;
        item.ToolTip = updated.ToolTip;
        AutomationProperties.SetName(item, AutomationProperties.GetName(updated));
    }

    private void SelectProfile(int index, bool capture = true)
    {
        if (capture)
            CaptureProfile();
        StopConnectionTest();
        ClearReport();

        if (!refreshingProfiles && profileList.SelectedIndex != index)
        {
            refreshingProfiles = true;
            profileList.SelectedIndex = index;
            refreshingProfiles = false;
        }
        editingProfile = index;
        if (index < 0)
        {
            var empty = new StackPanel();
            empty.Children.Add(Ui.Text("还没有模型服务", 17, true));
            empty.Children.Add(Ui.Text("添加常用厂商、本地模型或 OpenAI 兼容服务后，就可以使用 AI 动作。", 13, false, "Brush.Muted"));
            var add = Ui.Button("选择服务商", AddProfile, ButtonKind.Primary, Icons.Add);
            add.Margin = new Thickness(0, 12, 0, 0);
            add.HorizontalAlignment = HorizontalAlignment.Left;
            empty.Children.Add(add);
            profileDetail.Content = Ui.Card(empty);
            return;
        }

        // Recreate the password field to hide any revealed key when switching services.
        profileDetail.Content = null;
        DetachFields();
        var draft = profiles[index];
        var preset = ProviderPreset.Find(draft.Profile.PresetId);
        profileName.Text = draft.Profile.Name;
        profileAddress.Text = draft.Profile.BaseAddress;
        profileModel.Text = draft.Profile.Model;
        profileTemperature.Text = draft.Temperature;
        profileMaxTokens.Text = draft.MaxTokens;
        var key = new Ui.SecretInput(preset.RequiresKey ? "输入此服务商的 API 密钥" : "可选") { Secret = draft.Profile.ApiKey };
        profileKey = key;

        var body = new StackPanel();
        body.Children.Add(Ui.Text(preset.Name, 19, true));
        if (preset.Hint is not null)
            body.Children.Add(Ui.Text(preset.Hint, 12, false, "Brush.Muted"));
        AddField(body, "服务名称", profileName);
        AddField(body, "API 基础地址", profileAddress);

        AddField(body, "模型 ID", profileModel);
        if (preset.Models.Length > 0)
        {
            var models = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            foreach (string id in preset.Models)
            {
                var choice = Ui.Button(id, () => profileModel.Text = id, ButtonKind.Chip);
                choice.Margin = new Thickness(0, 0, 6, 4);
                models.Children.Add(choice);
            }
            body.Children.Add(models);
        }

        AddField(body, "API 密钥", key, "使用 Windows DPAPI 加密保存。", key.InputTarget);

        var parameters = new Grid();
        parameters.ColumnDefinitions.Add(new ColumnDefinition());
        parameters.ColumnDefinitions.Add(new ColumnDefinition());
        var tempField = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        var limitField = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
        AddField(tempField, "温度", profileTemperature, "0–2，留空使用服务默认值");
        AddField(limitField, "最大输出 Token 数", profileMaxTokens, "留空使用服务默认值");
        Grid.SetColumn(limitField, 1);
        parameters.Children.Add(tempField);
        parameters.Children.Add(limitField);
        body.Children.Add(parameters);
        body.Children.Add(Ui.Divider());

        var buttons = new WrapPanel();
        connectionButton = Ui.Button("测试连接", TestConnection, ButtonKind.Secondary, Icons.Link);
        var setDefault = Ui.Button("设为默认", SetDefaultProfile, ButtonKind.Secondary);
        setDefault.IsEnabled = defaultProfileId != draft.Profile.Id;
        var remove = Ui.Button("移除服务", DeleteProfile, ButtonKind.Ghost);
        foreach (var button in new[] { connectionButton, setDefault, remove })
        {
            button.Margin = new Thickness(0, 0, 6, 4);
            buttons.Children.Add(button);
        }
        if (defaultProfileId == draft.Profile.Id)
        {
            var badge = Ui.Text("默认服务", 12, true, "Brush.AccentText");
            badge.VerticalAlignment = VerticalAlignment.Center;
            buttons.Children.Add(badge);
        }
        body.Children.Add(buttons);

        key.Changed += ProfileConnectionEdited;
        profileDetail.Content = Ui.Card(body);
    }

    private void DetachFields()
    {
        foreach (var field in new[] { profileName, profileAddress, profileModel, profileTemperature, profileMaxTokens })
        {
            field.TextChanged -= ProfileInputChanged;
            if (field.Parent is Panel panel)
                panel.Children.Remove(field);
            field.TextChanged += ProfileInputChanged;
        }
    }

    private void ProfileInputChanged(object sender, TextChangedEventArgs e) => ProfileConnectionEdited();

    private void ProfileConnectionEdited()
    {
        if (connectionReported)
        {
            StopConnectionTest();
            ClearReport();
        }
    }

    private void SetDefaultProfile()
    {
        CaptureProfile();
        defaultProfileId = profiles[editingProfile].Profile.Id;
        RefreshProfileList(editingProfile);
    }

    private void DeleteProfile()
    {
        var id = profiles[editingProfile].Profile.Id;
        string message = actions.Any(action => action.ProfileId == id)
            ? "使用此服务的动作将改用默认服务。保存设置后移除该服务。"
            : "保存设置后移除该服务及其已保存的密钥。";
        if (System.Windows.MessageBox.Show(this, message, "移除模型服务", MessageBoxButton.OKCancel, MessageBoxImage.Question)
            != MessageBoxResult.OK)
            return;

        int index = editingProfile;
        profiles.RemoveAt(index);
        for (int i = 0; i < actions.Count; i++)
        {
            if (actions[i].ProfileId == id)
                actions[i] = actions[i] with { ProfileId = null };
        }
        if (defaultProfileId == id)
            defaultProfileId = profiles.Count > 0 ? profiles[0].Profile.Id : null;
        RefreshProfileList(Math.Min(index, profiles.Count - 1));
    }

    private async void TestConnection()
    {
        if (editingProfile < 0 || connectionButton is not { } button)
            return;

        CaptureProfile();
        StopConnectionTest();
        using var cancellation = new CancellationTokenSource();
        connectionTest = cancellation;
        button.IsEnabled = false;
        connectionReported = true;
        try
        {
            var profile = ReadProfile(editingProfile, requireConnection: true);
            Report($"正在测试 {profile.Name}…", Banner.Info);
            var elapsed = await chat.TestAsync(profile, cancellation.Token);
            if (connectionTest == cancellation)
                Report($"连接成功 · {profile.Model} · {(int)elapsed.TotalMilliseconds} ms", Banner.Success);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (InvalidOperationException error)
        {
            if (connectionTest == cancellation)
                Report(error.Message, Banner.Error);
        }
        finally
        {
            if (connectionTest == cancellation)
            {
                connectionTest = null;
                button.IsEnabled = true;
            }
        }
    }

    private ModelProfile ReadProfile(int index, bool requireConnection)
    {
        var profile = profiles[index].ToProfile(requireConnection);
        var previous = original.Profiles.FirstOrDefault(item => item.Id == profile.Id);
        if (previous is not null && profile.ApiKey.Length > 0 && profile.ApiKey == previous.ApiKey &&
            Uri.TryCreate(previous.BaseAddress, UriKind.Absolute, out var oldAddress) &&
            Uri.TryCreate(profile.BaseAddress, UriKind.Absolute, out var newAddress) &&
            !string.Equals(oldAddress.GetLeftPart(UriPartial.Authority), newAddress.GetLeftPart(UriPartial.Authority),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("API 地址的主机或协议已更改。请清空原密钥，或填入新地址对应的密钥。");
        }
        return profile;
    }

    private void StopConnectionTest()
    {
        connectionTest?.Cancel();
        connectionTest = null;
        connectionReported = false;
        if (connectionButton is not null)
            connectionButton.IsEnabled = true;
    }
}
