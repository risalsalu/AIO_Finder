using System.Threading.Tasks;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Domain.Interfaces;

public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByEmailAsync(string email);
    Task<User?> GetWithRefreshTokensAsync(string email);
    Task<bool> EmailExistsAsync(string email);
}
