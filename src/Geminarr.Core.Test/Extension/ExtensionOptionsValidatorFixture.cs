using Geminarr.Core.Extension;

namespace Geminarr.Core.Test.Extension;

public sealed class ExtensionOptionsValidatorFixture
{
    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(ExtensionOptions options) => new ExtensionOptionsValidator().Validate(null, options);

    [Theory]
    [InlineData(2)]
    [InlineData(45)]
    [InlineData(1_440)]
    public void should_accept_a_silence_inside_the_bounds(int minutes)
    {
        Validate(new ExtensionOptions { SilentAfterMinutes = minutes, RoundMinutes = 1 }).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1_441)]
    public void should_refuse_a_silence_outside_the_bounds_and_name_the_setting(int minutes)
    {
        var result = Validate(new ExtensionOptions { SilentAfterMinutes = minutes });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("GEMINARR__EXTENSION__SILENTAFTERMINUTES");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(44)]
    public void should_accept_an_interval_of_the_rounds_below_the_silence_delay(int minutes)
    {
        Validate(new ExtensionOptions { RoundMinutes = minutes }).Succeeded.Should().BeTrue();
    }

    [Fact]
    public void should_refuse_a_round_interval_that_is_not_below_the_silence_delay()
    {
        var result = Validate(new ExtensionOptions { RoundMinutes = 45, SilentAfterMinutes = 45 });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("GEMINARR__EXTENSION__ROUNDMINUTES").And.Contain("SILENTAFTERMINUTES");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1_441)]
    public void should_refuse_an_interval_of_the_rounds_outside_the_bounds_and_name_the_setting(int minutes)
    {
        var result = Validate(new ExtensionOptions { RoundMinutes = minutes, SilentAfterMinutes = 1_440 });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("GEMINARR__EXTENSION__ROUNDMINUTES");
    }

    [Fact]
    public void should_refuse_an_empty_package_folder_and_accept_the_defaults()
    {
        Validate(new ExtensionOptions { PackageFolder = " " }).Failed.Should().BeTrue();
        Validate(new ExtensionOptions()).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("https://geminarr.homelab.example")]
    [InlineData("https://geminarr.homelab.example/")]
    [InlineData("https://server-1:8282")]
    [InlineData(null)]
    [InlineData("")]
    public void should_accept_a_public_address_without_a_path(string? url)
    {
        Validate(new ExtensionOptions { PublicUrl = url }).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("geminarr.homelab.example")]
    [InlineData("ftp://geminarr.homelab.example")]
    [InlineData("https://geminarr.homelab.example/path")]
    [InlineData("https://geminarr.homelab.example/?a=b")]
    [InlineData("https://user:secret@geminarr.homelab.example")]
    public void should_refuse_what_is_not_an_address_to_build_on_and_name_the_setting(string url)
    {
        var result = Validate(new ExtensionOptions { PublicUrl = url });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("GEMINARR__EXTENSION__PUBLICURL").And.NotContain("secret");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    public void should_refuse_a_pace_of_the_history_that_is_not_between_a_minute_and_the_usual_pace(int minutes)
    {
        var result = Validate(new ExtensionOptions { HistoryRoundMinutes = minutes, RoundMinutes = 15 });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("GEMINARR__EXTENSION__HISTORYROUNDMINUTES");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(15)]
    public void should_accept_a_pace_of_the_history_from_a_minute_to_the_usual_pace(int minutes)
    {
        Validate(new ExtensionOptions { HistoryRoundMinutes = minutes, RoundMinutes = 15 }).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(61)]
    public void should_refuse_rounds_of_a_test_stack_that_are_not_between_two_seconds_and_a_minute(int seconds)
    {
        var result = Validate(new ExtensionOptions { TestRoundSeconds = seconds });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("GEMINARR__EXTENSION__TESTROUNDSECONDS");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(2)]
    [InlineData(60)]
    public void should_accept_rounds_of_a_test_stack_up_to_a_minute_and_none(int? seconds)
    {
        Validate(new ExtensionOptions { TestRoundSeconds = seconds }).Succeeded.Should().BeTrue();
    }
}
