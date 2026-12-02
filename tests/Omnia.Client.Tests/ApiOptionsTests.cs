using Omnia.Client.Services;

namespace Omnia.Client.Tests;

public sealed class ApiOptionsTests
{
    [Theory]
    [InlineData("http://localhost:8080")]
    [InlineData("http://127.0.0.1:8080")]
    [InlineData("https://relay.example.com")]
    public void Validate_AllowedUrls_DoNotThrow(string baseUrl)
    {
        new ApiOptions { BaseUrl = baseUrl }.Validate();
    }

    [Theory]
    [InlineData("http://relay.example.com")]
    [InlineData("ftp://relay.example.com")]
    [InlineData("not-a-url")]
    [InlineData("https://user:pass@relay.example.com")]
    [InlineData("https://relay.example.com?token=1")]
    public void Validate_RejectedUrls_Throw(string baseUrl)
    {
        Assert.Throws<InvalidOperationException>(() => new ApiOptions { BaseUrl = baseUrl }.Validate());
    }

    [Fact]
    public void BaseUri_RemotePlaintext_ThrowsBeforeAnyRequest()
    {
        var options = new ApiOptions { BaseUrl = "http://relay.example.com:8080" };

        Assert.Throws<InvalidOperationException>(() => options.BaseUri);
    }
}
