using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using LocalLeadAi.Domain.Interfaces;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class SearchHistoryController : ControllerBase
{
    private readonly IUnitOfWork _unitOfWork;

    public SearchHistoryController(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSearchHistory()
    {
        var userId = GetCurrentUserId();
        if (userId == null)
        {
            return Unauthorized("User is not authenticated.");
        }

        var history = await _unitOfWork.SearchHistories.GetByUserIdAsync(userId.Value);
        return Ok(history);
    }

    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> DeleteSearchHistory(Guid id)
    {
        var userId = GetCurrentUserId();
        if (userId == null)
        {
            return Unauthorized("User is not authenticated.");
        }

        var entry = await _unitOfWork.SearchHistories.GetByIdAsync(id);
        if (entry == null)
        {
            return NotFound("Search history entry not found.");
        }

        // Verify ownership (unless admin)
        var isAdmin = User.IsInRole("Admin");
        if (entry.UserId != userId && !isAdmin)
        {
            return Forbid("You do not have permission to delete this search history entry.");
        }

        await _unitOfWork.SearchHistories.DeleteAsync(entry);
        await _unitOfWork.CompleteAsync();

        return Ok(new { message = "Search history entry deleted successfully." });
    }

    private Guid? GetCurrentUserId()
    {
        var claimVal = User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
            ?? User.FindFirst("sub")?.Value;
        
        if (Guid.TryParse(claimVal, out var parsedGuid))
        {
            return parsedGuid;
        }
        return null;
    }
}
