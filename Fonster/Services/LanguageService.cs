using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;
using System.IO;

namespace Fonster.Services;

public class LanguageModel
{
    public string DisplayName { get; init; } = "";
    public string Code { get; init; } = "";
}

public class LanguageService
{
    public static LanguageService Instance { get; } = new();

    public event Action? LanguageChanged;

    // 以后只需往这里追加新语言即可
    public List<LanguageModel> SupportedLanguages { get; } =
    [
        new() { DisplayName = "简体中文", Code = "zh-CN" },
        new() { DisplayName = "English", Code = "en-US" } // 方便后续直接加
    ];

    private ResourceInclude? _currentLanguageResource;
    private string _currentLanguageCode = "";
    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Fonster", "language.txt");

    private LanguageService() { }

    /// <summary>
    /// 初始化加载默认语言
    /// </summary>
    public void Initialize(string defaultCode = "zh-CN")
    {
        string languageCode = defaultCode;
        try
        {
            if (File.Exists(_settingsPath))
                languageCode = File.ReadAllText(_settingsPath).Trim();
        }
        catch { }

        if (!IsSupported(languageCode)) languageCode = defaultCode;
        SetLanguage(languageCode, persist: false);
    }

    /// <summary>
    /// 切换语言（支持热更新）
    /// </summary>
    public void SetLanguage(string languageCode)
        => SetLanguage(languageCode, persist: true);

    private void SetLanguage(string languageCode, bool persist)
    {
        var language = SupportedLanguages.Find(item =>
            string.Equals(item.Code, languageCode, StringComparison.OrdinalIgnoreCase));
        if (language is null || string.Equals(_currentLanguageCode, language.Code, StringComparison.OrdinalIgnoreCase)) return;

        var app = Application.Current;
        if (app is null) return;

        // 统一从 Resources/Languages/ 找文件
        var uri = new Uri($"avares://Fonster/Resources/Languages/{languageCode}.axaml");
        var newResource = new ResourceInclude(uri)
        {
            Source = uri
        };

        if (_currentLanguageResource is not null)
        {
            app.Resources.MergedDictionaries.Remove(_currentLanguageResource);
        }

        app.Resources.MergedDictionaries.Add(newResource);
        _currentLanguageResource = newResource;
        _currentLanguageCode = language.Code;
        LanguageChanged?.Invoke();

        if (persist)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
                File.WriteAllText(_settingsPath, language.Code);
            }
            catch { }
        }
    }

    public string GetString(string key, string fallback)
    {
        if (Application.Current is { } app &&
            app.TryFindResource(key, out object? value) &&
            value is string text)
        {
            return text;
        }
        return fallback;
    }

    private bool IsSupported(string languageCode)
        => SupportedLanguages.Exists(item =>
            string.Equals(item.Code, languageCode, StringComparison.OrdinalIgnoreCase));
}
