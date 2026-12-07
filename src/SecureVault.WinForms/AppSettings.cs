using Microsoft.Extensions.Configuration;

namespace SecureVault.WinForms;

public static class AppSettings
{
    /// <summary>Reads ApiBaseUrl from appsettings.json (next to the exe). Throws a readable error if it is missing or wrong.</summary>
    public static Uri LoadApiBaseUrl()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(path))
            throw new InvalidOperationException($"Configuration file not found:\n{path}");

        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .Build();

        var text = config["ApiBaseUrl"];
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("appsettings.json has no \"ApiBaseUrl\" value.");

        // The trailing slash matters: without it "api/x" would replace the last path segment instead of appending
        if (!Uri.TryCreate(text.TrimEnd('/') + "/", UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException($"ApiBaseUrl \"{text}\" is not a valid http(s) address.");

        return uri;
    }
}
