using Microsoft.Extensions.Options;

namespace Geminarr.Core.Extension;

/// <summary>
/// The extension that reads the assistant in the browser container (ADR 0022), from the <c>Extension</c> section: the token that it presents, where its package is, and how long a silence is too long.
/// </summary>
public sealed class ExtensionOptions
{
    public const string SectionName = "Extension";

    /// <summary>The file that holds the token that the extension presents (a secret mounted as a file, never an environment variable). Without it nothing that the extension sends is accepted.</summary>
    public string? TokenFile { get; set; }

    /// <summary>The folder of the extension's package (<c>extension.json</c> and the signed <c>.crx</c>), relative to the application unless it is absolute.</summary>
    public string PackageFolder { get; set; } = "extension";

    /// <summary>The address by which the browser reaches Geminarr, when it is not the one of the request (a proxy that ends TLS): the update manifest of the extension names the package by it. Empty: the address of the request.</summary>
    public string? PublicUrl { get; set; }

    /// <summary>Minutes without a word of the extension about the assistant's page (a heartbeat is not one) after which the connection says `extension-silent` (the browser is not running it, or cannot reach Geminarr) or, when the extension still says that it is there, `unreachable` (the assistant's page does not answer).</summary>
    public int SilentAfterMinutes { get; set; } = 45;

    /// <summary>Minutes between two rounds of the extension: it says that it is there every half minute, and is asked for a round when what it said last is older than this. Keep it well below <see cref="SilentAfterMinutes"/>.</summary>
    public int RoundMinutes { get; set; } = 15;

    /// <summary>
    /// Minutes between two rounds while the history is walked (the last list asked for conversations that were never read): the extension opens no list while a page of its own is still open, so a round comes as soon as
    /// the last conversations were read, and no sooner than this (ADR 0029). At most <see cref="RoundMinutes"/>.
    /// </summary>
    public int HistoryRoundMinutes { get; set; } = 1;

    /// <summary>
    /// For a test stack only: the seconds between two rounds, which then replace both intervals above, so that a test does not wait for minutes. Never with a real account: the assistant would be read without a pause.
    /// Not set by default.
    /// </summary>
    public int? TestRoundSeconds { get; set; }
}

public sealed class ExtensionOptionsValidator : IValidateOptions<ExtensionOptions>
{
    public ValidateOptionsResult Validate(string? name, ExtensionOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.PublicUrl) && !IsBaseUrl(options.PublicUrl))
        {
            return ValidateOptionsResult.Fail("Extension:PublicUrl (GEMINARR__EXTENSION__PUBLICURL) must be an http or https address without a path, such as https://geminarr.homelab.example.");
        }

        if (options.SilentAfterMinutes is < 1 or > 1_440)
        {
            return ValidateOptionsResult.Fail("Extension:SilentAfterMinutes (GEMINARR__EXTENSION__SILENTAFTERMINUTES) must be between 1 and 1440.");
        }

        if (options.RoundMinutes is < 1 or > 1_440)
        {
            return ValidateOptionsResult.Fail("Extension:RoundMinutes (GEMINARR__EXTENSION__ROUNDMINUTES) must be between 1 and 1440.");
        }

        if (options.HistoryRoundMinutes < 1 || options.HistoryRoundMinutes > options.RoundMinutes)
        {
            return ValidateOptionsResult.Fail("Extension:HistoryRoundMinutes (GEMINARR__EXTENSION__HISTORYROUNDMINUTES) must be between 1 and Extension:RoundMinutes (GEMINARR__EXTENSION__ROUNDMINUTES).");
        }

        if (options.RoundMinutes >= options.SilentAfterMinutes)
        {
            return ValidateOptionsResult.Fail("Extension:RoundMinutes (GEMINARR__EXTENSION__ROUNDMINUTES) must be below Extension:SilentAfterMinutes (GEMINARR__EXTENSION__SILENTAFTERMINUTES): otherwise the reader is silent between two rounds.");
        }

        if (options.TestRoundSeconds is < 2 or > 60)
        {
            return ValidateOptionsResult.Fail("Extension:TestRoundSeconds (GEMINARR__EXTENSION__TESTROUNDSECONDS), for a test stack only, must be between 2 and 60, or not set.");
        }

        return string.IsNullOrWhiteSpace(options.PackageFolder)
            ? ValidateOptionsResult.Fail("Extension:PackageFolder (GEMINARR__EXTENSION__PACKAGEFOLDER) cannot be empty.")
            : ValidateOptionsResult.Success;
    }

    private static bool IsBaseUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.AbsolutePath == "/"
        && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment)
        && string.IsNullOrEmpty(uri.UserInfo);
}
