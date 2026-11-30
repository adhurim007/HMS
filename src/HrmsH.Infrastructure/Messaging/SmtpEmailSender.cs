using System.Net;
using System.Net.Mail;
using HrmsH.Application.Messaging;
using HrmsH.Domain.Messaging;
using Microsoft.Extensions.Configuration;

namespace HrmsH.Infrastructure.Messaging;

/// <summary>
/// Sends e-mail through SMTP. Configure "Messaging:Smtp" (Host, Port, User, Password, From, EnableSsl)
/// via user-secrets / environment variables. Without a Host the channel reports "not configured".
/// </summary>
public sealed class SmtpEmailSender : IMessageSender
{
    private readonly IConfiguration _configuration;

    public SmtpEmailSender(IConfiguration configuration) => _configuration = configuration;

    public MessageChannel Channel => MessageChannel.Email;

    private IConfigurationSection Smtp => _configuration.GetSection("Messaging:Smtp");

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Smtp["Host"]) && !string.IsNullOrWhiteSpace(Smtp["From"]);

    public async Task SendAsync(OutboundMessage message, CancellationToken ct)
    {
        var smtp = Smtp;
        using var client = new SmtpClient(smtp["Host"], int.TryParse(smtp["Port"], out var port) ? port : 587)
        {
            EnableSsl = !bool.TryParse(smtp["EnableSsl"], out var ssl) || ssl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
        };
        if (!string.IsNullOrWhiteSpace(smtp["User"]))
            client.Credentials = new NetworkCredential(smtp["User"], smtp["Password"]);

        using var mail = new MailMessage(smtp["From"]!, message.Recipient, message.Subject, message.Body);
        await client.SendMailAsync(mail, ct);
    }
}
