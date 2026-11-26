namespace Eyadty_API.Services;

public interface IPasswordResetEmailSender
{
    Task SendAsync(string recipient, string code, CancellationToken cancellationToken);
}
