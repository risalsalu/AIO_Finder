using Hangfire;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Moq;

namespace LocalLeadAi.UnitTests;
public class ContactBatchTests
{
    [Fact]
    public async Task AllCapturedLeadsGetResultsAndKnownClosureGoesToReviewWithoutMutation()
    {
        using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var actor=Guid.NewGuid();
        var closed=new Lead { CompanySlug="neoriz", Business=new Business { Name="Closed stay", City="Alappuzha", BusinessStatus="CLOSED_PERMANENTLY", Phone="+918148340688" } };
        var unknown=new Lead { CompanySlug="neoriz", Business=new Business { Name="Private client", Phone="+919000000000" } };
        var foreign=new Lead { CompanySlug="emblingo", Business=new Business { Name="Foreign lead" } };
        db.Leads.AddRange(closed,unknown,foreign);await db.SaveChangesAsync();
        var agent=new LocalAgentClient(new HttpClient(),Options.Create(new LocalAgentOptions()),new ConfigurationBuilder().Build());
        var service=new ContactBatchService(db,agent);
        var run=await service.Start("neoriz",actor,false,[closed.Id,unknown.Id,foreign.Id],Mock.Of<IBackgroundJobClient>());
        Assert.Equal(2,run.Items.Length);
        var same=await service.Start("neoriz",actor,false,[closed.Id],Mock.Of<IBackgroundJobClient>());
        Assert.Equal(run.RunId,same.RunId);
        await service.Process("neoriz",run.RunId);
        var result=await service.Read("neoriz");
        Assert.Equal("Completed",result!.Status);
        Assert.Contains(result.Items,i=>i.State=="KnownClosed" && i.ReviewId!=null);
        Assert.Contains(result.Items,i=>i.State=="NeedsIdentity");
        Assert.Equal("+918148340688",closed.Business.Phone);
        Assert.Equal("CLOSED_PERMANENTLY",closed.Business.BusinessStatus);
        Assert.Single(db.ReviewDrafts);Assert.Equal("Pending",db.ReviewDrafts.Single().Status);
        await service.Process("neoriz",run.RunId);Assert.Single(db.ReviewDrafts);
    }
}
