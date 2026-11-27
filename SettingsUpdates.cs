using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WpfMessageBox = System.Windows.MessageBox;
using WpfOrientation = System.Windows.Controls.Orientation;

namespace PopMiMi;

internal sealed partial class SettingsWindow
{
    private FrameworkElement BuildUpdateCard(Action exitApp)
    {
        var panel = new StackPanel();
        panel.Children.Add(Ui.Text("软件更新", 15, true));
        var updateStatus = Ui.Text($"当前版本 v{AppUpdates.VersionLabel}", 13, false, "Brush.Muted");
        updateStatus.Margin = new Thickness(0, 6, 0, 0);
        AutomationProperties.SetLiveSetting(updateStatus, AutomationLiveSetting.Polite);
        panel.Children.Add(updateStatus);
        var buttons = new WrapPanel { Orientation = WpfOrientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        panel.Children.Add(buttons);

        AppUpdate? update = null;
        CancellationTokenSource? operation = null;
        Closed += (_, _) => operation?.Cancel();

        var install = Ui.Button("下载并安装", async () => await RunAsync(InstallAsync, download: true), ButtonKind.Primary);
        install.Visibility = Visibility.Collapsed;
        var check = Ui.Button("检查更新", async () => await RunAsync(async token =>
        {
            update = null;
            install.Visibility = Visibility.Collapsed;
            updateStatus.Text = "正在检查 GitHub 更新…";
            update = await AppUpdates.CheckAsync(token);
            token.ThrowIfCancellationRequested();
            updateStatus.Text = update is null
                ? $"已是最新版本 v{AppUpdates.VersionLabel}。"
                : $"当前 v{AppUpdates.VersionLabel}，发现新版本 v{update.Version.ToString(3)}。";
            install.Visibility = update is null ? Visibility.Collapsed : Visibility.Visible;
        }, download: false));
        var releaseNotes = Ui.Button("查看发布记录", OpenReleases, ButtonKind.Ghost);
        foreach (var button in new[] { check, install, releaseNotes })
        {
            button.Margin = new Thickness(0, 0, 6, 4);
            buttons.Children.Add(button);
        }
        var card = Ui.Card(panel);
        card.Margin = new Thickness(0, 12, 0, 0);
        return card;

        async Task InstallAsync(CancellationToken token)
        {
            if (update is not { } available)
                return;
            updateStatus.Text = "正在下载安装包…";
            IProgress<int> progress = new Progress<int>(percent =>
            {
                if (operation?.Token == token && !token.IsCancellationRequested)
                    updateStatus.Text = $"正在下载安装包… {percent}%";
            });
            string installer = await AppUpdates.DownloadAsync(available, progress, token);
            bool launched = false;
            try
            {
                token.ThrowIfCancellationRequested();
                string version = $"v{available.Version.ToString(3)}";
                updateStatus.Text = $"已校验 {version} 安装包。";
                if (WpfMessageBox.Show(this,
                        $"安装 {version} 需要退出 PopMiMi。未保存的设置和结果窗口里的内容会丢失。现在继续吗？",
                        "安装 PopMiMi 更新", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK)
                {
                    using var process = Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true })
                        ?? throw new Win32Exception();
                    launched = true;
                    exitApp();
                }
                else
                {
                    updateStatus.Text = $"已取消安装 {version}。";
                }
            }
            finally
            {
                if (!launched)
                    AppUpdates.RemoveDownload(installer);
            }
        }

        async Task RunAsync(Func<CancellationToken, Task> run, bool download)
        {
            if (operation is not null)
                return;
            using var request = new CancellationTokenSource();
            operation = request;
            buttons.IsEnabled = false;
            try
            {
                await run(request.Token);
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (OperationCanceledException)
            {
                updateStatus.Text = "等待 GitHub 响应超时，请重试。";
            }
            catch (InvalidDataException error)
            {
                updateStatus.Text = error.Message;
            }
            catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                updateStatus.Text = "无法读取 GitHub 更新信息，请稍后重试。";
            }
            catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException or Win32Exception)
            {
                updateStatus.Text = download ? "无法下载或打开安装包，请重试。" : "无法连接 GitHub，请检查网络后重试。";
            }
            finally
            {
                operation = null;
                buttons.IsEnabled = true;
            }
        }

        void OpenReleases()
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo(AppUpdates.ReleasesUrl) { UseShellExecute = true });
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException)
            {
                updateStatus.Text = "无法打开浏览器。";
            }
        }
    }
}
