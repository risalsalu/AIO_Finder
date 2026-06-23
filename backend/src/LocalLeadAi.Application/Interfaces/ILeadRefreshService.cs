using System.Threading.Tasks;

namespace LocalLeadAi.Application.Interfaces;

public interface ILeadRefreshService
{
    Task RefreshAllLeadsAsync();
}
