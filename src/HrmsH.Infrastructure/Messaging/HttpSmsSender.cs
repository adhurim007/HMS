using System.Net.Http.Headers;
using System.Net.Http.Json;
using HrmsH.Application.Messaging;
using HrmsH.Domain.Messaging;
using Microsoft.Extensions.Configuration;

namespace HrmsH.Infrastructure.Messaging;

/// <summary>
/// Sends SMS through a provider's HTTP API. Configure "Messaging:Sms" (Url, ApiKey, From) via user-secrets /
/// environment variables. It posts JSON { from, to, text } with the key as a Bearer token; providers with another
/// format need their own sender. Without a Url the channel reports "not configured" and SMS messages are skipped.
/// </summary>
public sealed class HttpSmsSender : IMessageSender
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly IConfiguration _configuration;

    public HttpSmsSender(IConfiguration configuration) => _configuration = configuration;

    public MessageChannel Channel => MessageChannel.Sms;

    private IConfigurationSection Sms => _configuration.GetSection("Messaging:Sms");

    public bool IsConfigured => Uri.TryCreate(Sms["Url"], UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps;

    public async Task SendAsync(OutboundMessage message, CancellationToken ct)
    {
        var sms = Sms;
        using var request = new HttpRequestMessage(HttpMethod.Post, sms["Url"])
        {
            Content = JsonContent.Create(new { from = sms["From"], to = message.Recipient, text = message.Body })
        };
        if (!string.IsNullOrWhiteSpace(sms["ApiKey"]))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sms["ApiKey"]);
        using var response = await Http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"SMS provider answered {(int)response.StatusCode} {response.ReasonPhrase}.");
    }
}
