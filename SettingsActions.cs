using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WpfTextBox = System.Windows.Controls.TextBox;
using WpfCheckBox = System.Windows.Controls.CheckBox;

namespace PopMiMi;

internal sealed partial class SettingsWindow
{
    private readonly List<TextAction> actions = new();
    private readonly ListBox actionList = ItemList("划词动作列表");
    private readonly ContentControl actionDetail = new();
    private readonly WpfTextBox actionName = Ui.StyledTextBox();
    private readonly WpfTextBox systemPrompt = PromptBox(110);
    private readonly WpfTextBox userPrompt = PromptBox(96);
    private readonly WpfCheckBox actionEnabled = Toggle(false);
    private Guid? selectedActionProfile;
    private int editingAction = -1;
    private bool refreshingActions;

    private FrameworkElement BuildActionPage()
    {
        actionName.MaxLength = 28;
        actionList.SelectionChanged += (_, _) =>
        {
            if (!refreshingActions)
                SelectAction(actionList.SelectedIndex);
        };
        actionEnabled.Checked += (_, _) => UpdateEnabledAction();
        actionEnabled.Unchecked += (_, _) => UpdateEnabledAction();

        var add = Ui.Button("新建动作", AddAction, ButtonKind.Secondary, Icons.Add);
        RefreshActionList(0);
        return SplitPage(actionList, add, actionDetail);
    }

    private void AddAction()
    {
        CaptureAction();
        actions.Add(new(Guid.NewGuid().ToString("N"), "自定义动作", true, "", TextAction.SelectionToken));
        RefreshActionList(actions.Count - 1);
        actionName.Focus();
        actionName.SelectAll();
    }

    private void RefreshActionList(int index)
    {
        refreshingActions = true;
        actionList.Items.Clear();
        foreach (var action in actions)
            actionList.Items.Add(ActionListItem(action));
        actionList.SelectedIndex = index;
        refreshingActions = false;
        SelectAction(index, capture: false);
        if (actionList.SelectedItem is { } item)
            actionList.ScrollIntoView(item);
    }

    private static ListBoxItem ActionListItem(TextAction action)
    {
        string type = TextAction.DefaultFor(action.Id) is null ? "自定义" : "内置";
        return ListItem(action.Name.Length == 0 ? "未命名动作" : action.Name,
            $"{(action.Enabled ? "已启用" : "已停用")} · {type}");
    }

    private void CaptureAction()
    {
        if (editingAction < 0 || refreshingActions)
            return;

        var action = actions[editingAction] with
        {
            Name = actionName.Text.Trim(),
            Enabled = actionEnabled.IsChecked == true,
            SystemPrompt = systemPrompt.Text.Trim(),
            UserPrompt = userPrompt.Text.Trim(),
            ProfileId = selectedActionProfile
        };
        actions[editingAction] = action;
        var item = (ListBoxItem)actionList.Items[editingAction];
        var updated = ActionListItem(action);
        var content = updated.Content;
        updated.Content = null;
        item.Content = content;
        item.ToolTip = updated.ToolTip;
        AutomationProperties.SetName(item, AutomationProperties.GetName(updated));
    }

    private void UpdateEnabledAction()
    {
        if (!refreshingActions && editingAction >= 0)
            CaptureAction();
    }

    private void SelectAction(int index, bool capture = true)
    {
        if (capture)
            CaptureAction();
        ClearReport();
        if (actionList.SelectedIndex != index)
        {
            refreshingActions = true;
            actionList.SelectedIndex = index;
            refreshingActions = false;
        }
        editingAction = index;
        LoadActionEditor();
    }

    private void LoadActionEditor()
    {
        if (editingAction < 0)
            return;

        actionDetail.Content = null;
        foreach (var field in new FrameworkElement[] { actionName, actionEnabled, systemPrompt, userPrompt })
        {
            if (field.Parent is Panel panel)
                panel.Children.Remove(field);
        }

        var action = actions[editingAction];
        refreshingActions = true;
        actionName.Text = action.Name;
        actionEnabled.IsChecked = action.Enabled;
        refreshingActions = false;

        systemPrompt.Text = action.SystemPrompt;
        userPrompt.Text = action.UserPrompt;
        selectedActionProfile = action.ProfileId;

        var body = new StackPanel();
        body.Children.Add(ToggleRow("在划词时显示", "停用后可随时重新启用。", actionEnabled));
        AddField(body, "动作名称", actionName);

        var service = Ui.Button(ProfileChoiceLabel(selectedActionProfile), () => { }, ButtonKind.Secondary, Icons.ChevronDown);
        service.HorizontalAlignment = HorizontalAlignment.Left;
        service.Click += (_, _) =>
        {
            var choices = new List<(string Label, Action Select, bool Selected)>();
            void AddChoice(Guid? id, string label)
            {
                choices.Add((label, () =>
                {
                    selectedActionProfile = id;
                    Ui.SetButtonContent(service, label, Icons.ChevronDown);
                }, selectedActionProfile == id));
            }
            AddChoice(null, ProfileChoiceLabel(null));
            foreach (var draft in profiles)
                AddChoice(draft.Profile.Id, ProfileChoiceLabel(draft.Profile.Id));
            Ui.ShowChoices(service, choices);
        };
        AddField(body, "使用模型", service);
        AddField(body, "角色设定（System Prompt）", systemPrompt);
        AddField(body, "用户指令（User Prompt）", userPrompt,
            "用 {{text}} 指定选中文字的位置。省略时，选中文字会附在指令末尾。");
        body.Children.Add(Ui.Divider());

        var controls = new WrapPanel();
        var up = Ui.Button("上移", () => MoveAction(-1), ButtonKind.Secondary, Icons.ChevronUp);
        up.IsEnabled = editingAction > 0;
        var down = Ui.Button("下移", () => MoveAction(1), ButtonKind.Secondary, Icons.ChevronDown);
        down.IsEnabled = editingAction < actions.Count - 1;
        var resetOrRemove = TextAction.DefaultFor(action.Id) is { } defaults
            ? Ui.Button("恢复默认提示词", () =>
            {
                systemPrompt.Text = defaults.SystemPrompt;
                userPrompt.Text = defaults.UserPrompt;
            }, ButtonKind.Ghost)
            : Ui.Button("删除动作", DeleteAction, ButtonKind.Ghost);
        foreach (var button in new[] { up, down, resetOrRemove })
        {
            button.Margin = new Thickness(0, 0, 6, 4);
            controls.Children.Add(button);
        }
        body.Children.Add(controls);
        actionDetail.Content = Ui.Card(body);
    }

    private string ProfileChoiceLabel(Guid? id)
    {
        var draft = profiles.FirstOrDefault(item => item.Profile.Id == (id ?? defaultProfileId));
        string name = draft?.Profile.Name is { Length: > 0 } label ? label : "未配置服务";
        return id is null ? $"默认服务 · {name}" : name;
    }

    private void MoveAction(int offset)
    {
        CaptureAction();
        int destination = editingAction + offset;
        (actions[destination], actions[editingAction]) = (actions[editingAction], actions[destination]);
        RefreshActionList(destination);
    }

    private void DeleteAction()
    {
        if (System.Windows.MessageBox.Show(this, "保存设置后删除此自定义动作。", "删除动作",
            MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
            return;

        actions.RemoveAt(editingAction);
        RefreshActionList(Math.Min(editingAction, actions.Count - 1));
    }
}
