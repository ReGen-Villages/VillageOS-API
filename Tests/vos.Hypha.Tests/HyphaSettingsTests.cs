using FluentAssertions;
using Xunit;

namespace vos.Hypha.Tests;

public class HyphaSettingsTests
{
    private const string Address = "https://hypha.test";
    private const string SignInServer = "https://sign-in.test";

    private static Func<string, string?> Environment(params (string Name, string Value)[] set) =>
        name => set.Where(setting => setting.Name == name).Select(setting => setting.Value).FirstOrDefault();

    [Fact]
    public void By_default_Hypha_answers_on_the_local_transport_and_holds_the_default_number_of_callers()
    {
        var settings = HyphaSettings.Parse([], Environment());

        settings.Transport.Should().Be(HyphaTransport.Local);
        settings.HeldCallers.Should().Be(1000);
    }

    [Fact]
    public void The_https_transport_is_chosen_on_the_command_line()
    {
        HyphaSettings.Parse(["--transport=http"], Environment(("VOS_HYPHA_URL", Address), ("VOS_SIGN_IN_SERVER_URL", SignInServer)))
            .Transport.Should().Be(HyphaTransport.Https);
    }

    [Fact]
    public void Hyphas_address_is_read_from_the_command_line_before_the_environment()
    {
        var environment = Environment(("VOS_HYPHA_URL", "https://from-the-environment.test"));

        HyphaSettings.Parse(["--hypha-url=" + Address], environment).HyphaUrl.Should().Be(Address);
        HyphaSettings.Parse([], environment).HyphaUrl.Should().Be("https://from-the-environment.test");
    }

    [Fact]
    public void The_sign_in_server_is_read_from_the_command_line_before_the_environment()
    {
        var environment = Environment(("VOS_SIGN_IN_SERVER_URL", "https://from-the-environment.test"));

        HyphaSettings.Parse(["--sign-in-server-url=" + SignInServer], environment)
            .SignInServerUrl.Should().Be(SignInServer);
        HyphaSettings.Parse([], environment).SignInServerUrl.Should().Be("https://from-the-environment.test");
    }

    [Fact]
    public void The_number_of_held_callers_is_read_from_the_environment()
    {
        HyphaSettings.Parse([], Environment(("VOS_HYPHA_HELD_CALLERS", "250"))).HeldCallers.Should().Be(250);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("many")]
    public void A_number_of_held_callers_that_is_not_a_positive_whole_number_stops_the_start_naming_the_setting(string set)
    {
        var parsing = () => HyphaSettings.Parse([], Environment(("VOS_HYPHA_HELD_CALLERS", set)));

        parsing.Should().Throw<ArgumentException>().Which.Message.Should().Contain("VOS_HYPHA_HELD_CALLERS");
    }

    [Fact]
    public void The_https_transport_without_Hyphas_address_stops_the_start_naming_the_setting()
    {
        var parsing = () => HyphaSettings.Parse(["--transport=http"], Environment());

        parsing.Should().Throw<ArgumentException>().Which.Message.Should().Contain("VOS_HYPHA_URL");
    }

    [Fact]
    public void The_https_transport_without_a_sign_in_server_stops_the_start_naming_the_setting()
    {
        var parsing = () => HyphaSettings.Parse(["--transport=http"], Environment(("VOS_HYPHA_URL", Address)));

        parsing.Should().Throw<ArgumentException>().Which.Message.Should().Contain("VOS_SIGN_IN_SERVER_URL");
    }

    [Fact]
    public void The_local_transport_needs_no_sign_in_server()
    {
        HyphaSettings.Parse([], Environment()).SignInServerUrl.Should().BeNull();
    }

    [Fact]
    public void The_intake_services_address_is_read_from_the_command_line_before_the_environment()
    {
        var environment = Environment(("VOS_INTAKE_URL", "https://from-the-environment.test"));

        HyphaSettings.Parse(["--intake-url=https://intake.test"], environment).IntakeUrl.Should().Be("https://intake.test");
        HyphaSettings.Parse([], environment).IntakeUrl.Should().Be("https://from-the-environment.test");
    }

    [Fact]
    public void The_public_forms_address_is_read_from_the_command_line_before_the_environment()
    {
        var environment = Environment(("VOS_PUBLIC_FORM_URL", "https://from-the-environment.test"));

        HyphaSettings.Parse(["--public-form-url=https://form.test"], environment).PublicFormUrl.Should().Be("https://form.test");
        HyphaSettings.Parse([], environment).PublicFormUrl.Should().Be("https://from-the-environment.test");
    }

    [Fact]
    public void Without_either_setting_no_intake_service_or_public_form_is_named()
    {
        var settings = HyphaSettings.Parse([], Environment());

        settings.IntakeUrl.Should().BeNull();
        settings.PublicFormUrl.Should().BeNull();
    }
}
