using System;
using System.Threading.Tasks;

namespace LocalLeadAi.Application.Interfaces;

public interface IWebsiteAnalysisService
{
    Task AnalyzeWebsiteAsync(Guid businessId);
}
