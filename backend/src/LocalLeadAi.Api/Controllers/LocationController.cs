using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Interfaces;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class LocationController : ControllerBase
{
    private readonly ILocationService _locationService;
    private readonly IUnitOfWork _unitOfWork;

    public LocationController(ILocationService locationService, IUnitOfWork unitOfWork)
    {
        _locationService = locationService;
        _unitOfWork = unitOfWork;
    }

    [HttpGet("reverse-geocode")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(GeocodeResult))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ReverseGeocode([FromQuery] double lat, [FromQuery] double lng, [FromQuery] double accuracy = 0)
    {
        if (lat < -90 || lat > 90 || lng < -180 || lng > 180)
        {
            return BadRequest("Invalid coordinates.");
        }

        var result = await _locationService.ReverseGeocodeAsync(lat, lng);
        if (result == null)
        {
            return NotFound("Address not found for these coordinates.");
        }

        // Maintain location history
        var userId = GetCurrentUserId();
        if (userId.HasValue)
        {
            var history = new LocationHistory
            {
                UserId = userId.Value,
                Latitude = lat,
                Longitude = lng,
                Accuracy = accuracy,
                City = result.City,
                District = result.District,
                State = result.State,
                Country = result.Country,
                PostalCode = result.PostalCode,
                CompanySlug = CompanyContext.ResolveCompany(User, Request)
            };
            await _unitOfWork.LocationHistories.AddAsync(history);
            await _unitOfWork.CompleteAsync();
        }

        return Ok(result);
    }

    [HttpGet("search")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<LocationSuggestion>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SearchLocation([FromQuery] string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return BadRequest("Query string is required.");
        }

        var suggestions = await _locationService.SearchLocationAsync(query);
        return Ok(suggestions);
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
