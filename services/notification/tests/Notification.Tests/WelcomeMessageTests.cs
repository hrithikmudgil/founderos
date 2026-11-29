using Notifications.Domain;
using Notifications.Email;
using Microsoft.Extensions.Configuration;

namespace Notifications.Tests;

public class WelcomeMessageTests
{
    [Theory]
    [InlineData("Founder", "add your first product")]
    [InlineData("founder", "add your first product")]
    [InlineData("Investor", "ticket range")]
    [InlineData("Mentor", "structured feedback")]
    [InlineData("Alien", "so the right people can find you")]
    [InlineData(null, "so the right people can find you")]
    public void Next_step_fits_the_role(string? role, string expected)
    {
        var message = WelcomeMessage.For("Asha", role);
        Assert.Contains(expected, message.Body, StringComparison.Ordinal);
        Assert.Contains(message.Body, message.EmailText, StringComparison.Ordinal);
    }

    [Fact]
    public void Title_subject_and_greeting_use_the_name()
    {
        var message = WelcomeMessage.For("  Asha   Verma ", "Founder");
        Assert.Equal("Welcome to FounderOS, Asha Verma!", message.Title);
        Assert.Equal(message.Title, message.EmailSubject);
        Assert.StartsWith("Hello Asha Verma,\n", message.EmailText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u0007\u0001")]
    public void Missing_name_gives_a_generic_greeting(string? name)
    {
        var message = WelcomeMessage.For(name, "Founder");
        Assert.Equal("Welcome to FounderOS!", message.Title);
        Assert.StartsWith("Hello,\n", message.EmailText, StringComparison.Ordinal);
    }

    [Fact]
    public void Name_is_cleaned_and_capped()
    {
        Assert.Equal("Asha Verma", WelcomeMessage.CleanName("Asha\r\nVerma\u0000"));
        var longName = new string('a', 150);
        Assert.Equal(WelcomeMessage.MaxNameLength, WelcomeMessage.CleanName(longName)!.Length);
    }
}

public class EmailOptionsTests
{
    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    [Fact]
    public void No_host_means_email_is_off()
    {
        Assert.False(EmailOptions.Load(Config()).Enabled);
        Assert.False(EmailOptions.Load(Config(("SMTP_HOST", "  "))).Enabled);
    }

    [Fact]
    public void Host_and_port_are_read()
    {
        var options = EmailOptions.Load(Config(("SMTP_HOST", " mailpit "), ("SMTP_PORT", "1025")));
        Assert.True(options.Enabled);
        Assert.Equal("mailpit", options.Host);
        Assert.Equal(1025, options.Port);
        Assert.Equal(EmailOptions.DefaultPort, EmailOptions.Load(Config(("SMTP_HOST", "mailpit"))).Port);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("70000")]
    [InlineData("-1")]
    public void Invalid_port_fails_at_start_up(string port)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => EmailOptions.Load(Config(("SMTP_HOST", "mailpit"), ("SMTP_PORT", port))));
        Assert.Contains("SMTP_PORT", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Retry_delay_doubles_up_to_the_cap()
    {
        var options = new EmailOptions();
        Assert.Equal(TimeSpan.FromSeconds(5), options.RetryDelay(1));
        Assert.Equal(TimeSpan.FromSeconds(10), options.RetryDelay(2));
        Assert.Equal(TimeSpan.FromSeconds(40), options.RetryDelay(4));
        Assert.Equal(TimeSpan.FromMinutes(5), options.RetryDelay(10));
        Assert.Equal(TimeSpan.FromMinutes(5), options.RetryDelay(100));
    }
}
