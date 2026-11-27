using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace PopMiMi;

internal static class SettingsStore
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PopMiMi");

    private static readonly string ConfigPath = Path.Combine(Folder, "settings.json");

    private sealed record StoredProfile(Guid Id, string PresetId, string Name, string BaseAddress, string Model,
        string ProtectedKey, double? Temperature, int? MaxTokens);

    private sealed record StoredSettings(StoredProfile[]? Profiles, Guid? DefaultProfileId, TextAction[]? Actions,
        bool CompatibilityMode, ThemeMode? Theme, string? BaseAddress, string? Model, string? ProtectedKey);

    internal static (AppSettings Settings, string? Notice) Load()
    {
        try
        {
            if (!File.Exists(ConfigPath))
                return (AppSettings.Empty, null);

            var stored = JsonSerializer.Deserialize<StoredSettings>(File.ReadAllText(ConfigPath))
                ?? throw new JsonException();
            bool unreadableKey = false;
            var profiles = new List<ModelProfile>();
            var ids = new HashSet<Guid>();
            var defaultProfileId = stored.DefaultProfileId;

            if (stored.Profiles is not null)
            {
                foreach (var profile in stored.Profiles)
                {
                    if (profile is null || profile.Id == Guid.Empty || !ids.Add(profile.Id))
                        continue;
                    profiles.Add(new(profile.Id, profile.PresetId ?? "custom", profile.Name ?? "模型服务",
                        profile.BaseAddress ?? "", profile.Model ?? "", ReadKey(profile.ProtectedKey, ref unreadableKey),
                        profile.Temperature, profile.MaxTokens));
                }
            }
            else if (!string.IsNullOrWhiteSpace(stored.BaseAddress) || !string.IsNullOrWhiteSpace(stored.Model))
            {
                string address = stored.BaseAddress?.Trim() ?? "";
                var preset = ProviderPreset.MatchAddress(address);
                // Older custom endpoints did not require a key, including proxies on a preset's host.
                if (string.IsNullOrEmpty(stored.ProtectedKey) && preset.RequiresKey)
                    preset = ProviderPreset.Custom;
                var legacy = new ModelProfile(Guid.NewGuid(), preset.Id,
                    preset == ProviderPreset.Custom ? "原有模型服务" : preset.Name,
                    address, stored.Model ?? "", ReadKey(stored.ProtectedKey, ref unreadableKey));
                profiles.Add(legacy);
                defaultProfileId = legacy.Id;
                ids.Add(legacy.Id);
            }

            var actions = new List<TextAction>();
            var actionIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var action in stored.Actions ?? [])
            {
                if (action is null || string.IsNullOrWhiteSpace(action.Id) || string.IsNullOrWhiteSpace(action.Name) ||
                    !actionIds.Add(action.Id))
                    continue;
                actions.Add(action with
                {
                    SystemPrompt = action.SystemPrompt ?? "",
                    UserPrompt = action.UserPrompt ?? "",
                    ProfileId = action.ProfileId is Guid id && ids.Contains(id) ? id : null
                });
            }
            foreach (var action in TextAction.BuiltIns(enableTranslation: stored.Profiles is null && stored.Theme is not null))
            {
                if (actionIds.Add(action.Id))
                    actions.Add(action);
            }

            var theme = stored.Theme is { } mode && Enum.IsDefined(mode) ? mode : ThemeMode.System;
            string? notice = unreadableKey ? "有模型服务的密钥无法解密，请在对应服务中重新输入。" : null;
            if (defaultProfileId is not Guid savedDefault || !ids.Contains(savedDefault))
                defaultProfileId = profiles.Count == 0 ? null : profiles[0].Id;
            return (new(profiles.ToArray(), defaultProfileId, actions.ToArray(), stored.CompatibilityMode, theme), notice);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return (AppSettings.Empty, "无法读取本地设置，请重新配置。");
        }
    }

    private static string ReadKey(string? protectedKey, ref bool unreadable)
    {
        if (string.IsNullOrEmpty(protectedKey))
            return "";
        try
        {
            return Encoding.UTF8.GetString(Protect(Convert.FromBase64String(protectedKey), encrypt: false));
        }
        catch (Exception error) when (error is Win32Exception or FormatException)
        {
            unreadable = true;
            return "";
        }
    }

    internal static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Folder);
        var profiles = new List<StoredProfile>();
        foreach (var profile in settings.Profiles)
        {
            string key = profile.ApiKey.Length == 0
                ? ""
                : Convert.ToBase64String(Protect(Encoding.UTF8.GetBytes(profile.ApiKey), encrypt: true));
            profiles.Add(new(profile.Id, profile.PresetId, profile.Name, profile.BaseAddress, profile.Model,
                key, profile.Temperature, profile.MaxTokens));
        }

        var stored = new StoredSettings(profiles.ToArray(), settings.DefaultProfileId,
            System.Linq.Enumerable.ToArray(settings.Actions), settings.CompatibilityMode, settings.Theme, null, null, null);
        string temporary = ConfigPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(stored, new JsonSerializerOptions
            {
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
                WriteIndented = true
            }));
            File.Move(temporary, ConfigPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        internal int Size;
        internal nint Data;
    }

    private static byte[] Protect(byte[] bytes, bool encrypt)
    {
        var input = new Blob { Size = bytes.Length, Data = Marshal.AllocHGlobal(bytes.Length) };
        Blob output = default;
        try
        {
            Marshal.Copy(bytes, 0, input.Data, bytes.Length);
            const uint forbidUi = 1;
            bool success = encrypt
                ? CryptProtectData(ref input, null, 0, 0, 0, forbidUi, out output)
                : CryptUnprotectData(ref input, 0, 0, 0, 0, forbidUi, out output);
            if (!success)
                throw new Win32Exception(Marshal.GetLastWin32Error());

            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, result.Length);
            return result;
        }
        finally
        {
            if (output.Data != 0)
                LocalFree(output.Data);
            Marshal.FreeHGlobal(input.Data);
        }
    }

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref Blob input, string? description, nint entropy,
        nint reserved, nint prompt, uint flags, out Blob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref Blob input, nint description, nint entropy,
        nint reserved, nint prompt, uint flags, out Blob output);

    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);
}

internal static class StartupRegistry
{
    internal const string Argument = "--startup";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "PopMiMi";

    internal static bool IsRegistryError(Exception error) =>
        error is UnauthorizedAccessException or SecurityException or IOException;

    internal static string? ReadCommand()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(ValueName) as string;
    }

    internal static string CommandForCurrentApp()
    {
        if (Environment.ProcessPath is not { } path)
            throw new InvalidOperationException("无法确定 PopMiMi 的安装位置，请从解压目录启动。");

        string command = $"\"{path}\" {Argument}";
        if (command.Length > 260)
            throw new InvalidOperationException("程序路径过长，请将 PopMiMi 移到更短的路径，再启用自动启动。");
        return command;
    }

    internal static void WriteCommand(string? command)
    {
        if (command is null)
        {
            using var existing = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            existing?.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }

        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new IOException("Cannot open the startup registry key.");
        key.SetValue(ValueName, command, RegistryValueKind.String);
    }
}
