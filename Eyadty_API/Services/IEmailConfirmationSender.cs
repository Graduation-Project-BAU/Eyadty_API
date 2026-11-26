namespace Eyadty_API.Services;

public interface IEmailConfirmationSender
{
    Task SendConfirmationAsync(
        string recipient,
        string code,
        CancellationToken cancellationToken);
}