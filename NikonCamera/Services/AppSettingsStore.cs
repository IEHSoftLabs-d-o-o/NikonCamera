using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;

namespace NikonCamera.Services;

public sealed class AppSettings
{
    public const string DefaultFotoFolder = @"C:\Fotos";
    public const string DefaultBaseUrl = "https://arianalab.drberns.de";
    public const string DefaultUsername = "ArianaLab.NikonCamera";
    public const string DefaultPassword = "ArianaLab.NikonCamera";
    public const string DefaultArianaLabClient = @"C:\LK\Tools\Ariana Lab Client\ArianaLabClient.UI.exe";

    public double Angle { get; set; }
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public double WindowWidth { get; set; } = 1000;
    public double WindowHeight { get; set; } = 800;
    public double WindowLeft { get; set; }
    public double WindowTop { get; set; }
    public WindowState WindowState { get; set; } = WindowState.Normal;
    public string FotoFolder { get; set; } = DefaultFotoFolder;
    public string BaseUrl { get; set; } = DefaultBaseUrl;
    public string ArianaLabClient { get; set; } = DefaultArianaLabClient;
    public string Username { get; set; } = DefaultUsername;
    public string? PasswordProtected { get; set; }

    [JsonIgnore]
    public string Password { get; set; } = DefaultPassword;
}

public sealed class AppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NikonCamera",
        "settings.json");

    public AppSettings Load()
    {
        if (!File.Exists(FilePath))
            return new AppSettings();

        try
        {
            var json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            MigrateArianaLabClient(json, settings);
            MigrateAuth(json, settings);
            settings.Password = Unprotect(settings.PasswordProtected, AppSettings.DefaultPassword);
            if (string.IsNullOrWhiteSpace(settings.Username))
                settings.Username = AppSettings.DefaultUsername;
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return new AppSettings();
        }
    }

    private static void MigrateArianaLabClient(string json, AppSettings settings)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || document.RootElement.TryGetProperty(nameof(AppSettings.ArianaLabClient), out _)
            || !document.RootElement.TryGetProperty("ArianaLabClientPath", out var pathElement)
            || !document.RootElement.TryGetProperty("ArianaLabClientExecutable", out var executableElement))
            return;

        var path = pathElement.GetString();
        var executable = executableElement.GetString();
        if (!string.IsNullOrWhiteSpace(path) && !string.IsNullOrWhiteSpace(executable))
            settings.ArianaLabClient = Path.Combine(path, executable);
    }

    private static void MigrateAuth(string json, AppSettings settings)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            return;

        var hasUsername = document.RootElement.TryGetProperty(nameof(AppSettings.Username), out var usernameElement)
            && !string.IsNullOrWhiteSpace(usernameElement.GetString());
        if (hasUsername)
            return;

        if (!document.RootElement.TryGetProperty("AuthProtected", out var authProtectedElement))
            return;

        var auth = Unprotect(authProtectedElement.GetString(), AppSettings.DefaultUsername + ":" + AppSettings.DefaultPassword);
        var separatorIndex = auth.IndexOf(':');
        if (separatorIndex < 0)
        {
            settings.Username = string.IsNullOrWhiteSpace(auth) ? AppSettings.DefaultUsername : auth;
            settings.Password = AppSettings.DefaultPassword;
            settings.PasswordProtected = Protect(settings.Password);
            return;
        }

        settings.Username = auth[..separatorIndex];
        settings.Password = auth[(separatorIndex + 1)..];
        if (string.IsNullOrWhiteSpace(settings.Username))
            settings.Username = AppSettings.DefaultUsername;
        if (string.IsNullOrWhiteSpace(settings.Password))
            settings.Password = AppSettings.DefaultPassword;
        settings.PasswordProtected = Protect(settings.Password);
    }

    public void Save(AppSettings settings)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        settings.PasswordProtected = Protect(settings.Password);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, JsonOptions));
    }

    private static string Unprotect(string? protectedValue, string defaultValue)
    {
        if (string.IsNullOrWhiteSpace(protectedValue))
            return defaultValue;

        try
        {
            var protectedBytes = Convert.FromBase64String(protectedValue);
            var bytes = ProtectedData.Unprotect(protectedBytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
            var value = Encoding.UTF8.GetString(bytes);
            return string.IsNullOrWhiteSpace(value) ? defaultValue : value;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return defaultValue;
        }
    }

    private static string Protect(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var protectedBytes = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(value),
            optionalEntropy: null,
            DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(protectedBytes);
    }
}
