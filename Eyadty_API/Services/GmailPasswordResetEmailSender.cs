using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text;
using System.Text.Json;

namespace Eyadty_API.Services;

public sealed class GmailPasswordResetEmailSender(
    HttpClient client,
    IConfiguration configuration)
    : IPasswordResetEmailSender, IEmailConfirmationSender
{
    public Task SendAsync(
        string recipient,
        string code,
        CancellationToken cancellationToken)
    {
        var body =
            $"Your Eyadty password reset code is: {code}\r\n\r\n" +
            "This code expires in 10 minutes. " +
            "If you did not request it, ignore this email. " +
            "Never share the code.";

        return SendMessageAsync(
            recipient,
            "Eyadty password reset code",
            body,
            cancellationToken);
    }

    public Task SendConfirmationAsync(
        string recipient,
        string code,
        CancellationToken cancellationToken)
    {
        var body =
            $"Your Eyadty email confirmation code is: {code}\r\n\r\n" +
            "Enter this code to confirm your email address. " +
            "This code expires in 10 minutes. " +
            "If you did not request it, ignore this email. " +
            "Never share the code.";

        return SendMessageAsync(
            recipient,
            "Eyadty email confirmation code",
            body,
            cancellationToken);
    }

    private async Task SendMessageAsync(
        string recipient,
        string subject,
        string body,
        CancellationToken cancellationToken)
    {
        string Setting(string name)
        {
            var value = configuration[$"Gmail:{name}"];

            return !string.IsNullOrWhiteSpace(value)
                ? value
                : throw new InvalidOperationException(
                    "Gmail sending is not configured.");
        }

        var sender = Setting("SenderEmail");

        foreach (var address in new[] { sender, recipient })
        {
            if (address.Contains('\r') ||
                address.Contains('\n') ||
                new MailAddress(address).Address != address)
            {
                throw new InvalidOperationException(
                    "Invalid mail address.");
            }
        }

        using var tokenResponse = await client.PostAsync(
            "https://oauth2.googleapis.com/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = Setting("ClientId"),
                ["client_secret"] = Setting("ClientSecret"),
                ["refresh_token"] = Setting("RefreshToken"),
                ["grant_type"] = "refresh_token"
            }),
            cancellationToken);

        tokenResponse.EnsureSuccessStatusCode();

        using var token = JsonDocument.Parse(
            await tokenResponse.Content.ReadAsStringAsync(
                cancellationToken));

        var mime =
            $"From: Eyadty <{sender}>\r\n" +
            $"To: {recipient}\r\n" +
            $"Subject: {subject}\r\n" +
            "MIME-Version: 1.0\r\n" +
            "Content-Type: text/plain; charset=utf-8\r\n" +
            "Content-Transfer-Encoding: base64\r\n\r\n" +
            Convert.ToBase64String(
                Encoding.UTF8.GetBytes(body),
                Base64FormattingOptions.InsertLineBreaks);

        var raw = Convert.ToBase64String(
                Encoding.UTF8.GetBytes(mime))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "https://gmail.googleapis.com/gmail/v1/users/me/messages/send");

        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            token.RootElement.GetProperty("access_token").GetString());

        request.Content = JsonContent.Create(new { raw });

        using var response = await client.SendAsync(
            request,
            cancellationToken);

        response.EnsureSuccessStatusCode();
    }
}