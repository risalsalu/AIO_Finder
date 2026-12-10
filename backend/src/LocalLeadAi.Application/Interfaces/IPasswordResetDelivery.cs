namespace LocalLeadAi.Application.Interfaces;

public interface IPasswordResetDelivery
{
    bool IsAvailable { get; }
    Task SendAsync(string email, string token);
}
