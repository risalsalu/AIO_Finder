using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Domain.Interfaces;
using StackExchange.Redis;
using Hangfire;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Infrastructure.Services;

namespace LocalLeadAi.Api.Controllers;

[Authorize(Roles = "Admin")]
[ApiController]
[Route("api/[controller]")]
public class AdminController : ControllerBase
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IConnectionMultiplexer? _redis;
    private readonly IBackgroundJobClient _backgroundJobs;
    private readonly LocalAgentClient _agent;

    public AdminController(IUnitOfWork unitOfWork, IServiceProvider serviceProvider, IBackgroundJobClient backgroundJobs, LocalAgentClient agent)
    {
        _unitOfWork = unitOfWork;
        _redis = (IConnectionMultiplexer?)serviceProvider.GetService(typeof(IConnectionMultiplexer));
        _backgroundJobs = backgroundJobs;
        _agent = agent;
    }

    [HttpGet("users")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListUsers()
    {
        var users = await _unitOfWork.Users.ListAllAsync();
        return Ok(users.Select(u => new
        {
            u.Id,
            u.Email,
            u.FirstName,
            u.LastName,
            Role = u.Role.ToString(),
            u.CompanySlug,
            u.CreatedAt
        }));
    }

    [HttpPost("refresh-leads")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public IActionResult RefreshLeads()
    {
        _backgroundJobs.Enqueue<ILeadRefreshService>(x => x.RefreshAllLeadsAsync());
        return Accepted(new { message = "Lead refresh job queued successfully." });
    }

    [HttpPut("users/{id}/role")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ChangeUserRole(Guid id, [FromBody] string newRole)
    {
        var user = await _unitOfWork.Users.GetByIdAsync(id);
        if (user == null)
        {
            return NotFound("User not found.");
        }

        if (!Enum.TryParse<UserRole>(newRole, out var roleEnum))
        {
            return BadRequest("Invalid role. Role must be 'User' or 'Admin'.");
        }

        user.Role = roleEnum;
        user.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.CompleteAsync();

        return Ok(new { message = $"User role updated to '{newRole}'." });
    }

    [HttpGet("health")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> CheckHealth()
    {
        bool dbHealthy = false;
        try
        {
            // Simple check: list user count
            var users = await _unitOfWork.Users.ListAllAsync();
            dbHealthy = true;
        }
        catch
        {
            dbHealthy = false;
        }

        bool redisHealthy = false;
        if (_redis != null)
        {
            redisHealthy = _redis.IsConnected;
        }

        return Ok(new
        {
            database = dbHealthy ? "Healthy" : "Unreachable",
            redis = redisHealthy ? "Healthy" : "Offline / Unused",
            hangfire = "Active",
            localAgent = await _agent.GetStatusAsync(HttpContext.RequestAborted),
            systemTime = DateTime.UtcNow
        });
    }

    [HttpGet("logs")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult ReadLogs()
    {
        try
        {
            var logsDir = Path.Combine(Directory.GetCurrentDirectory(), "logs");
            if (!Directory.Exists(logsDir))
            {
                return Ok(new[] { "No logs recorded yet." });
            }

            var logFiles = Directory.GetFiles(logsDir, "localleadai-*.txt");
            if (logFiles.Length == 0)
            {
                return Ok(new[] { "No logs files found." });
            }

            // Get the latest file
            var latestFile = logFiles.OrderByDescending(f => System.IO.File.GetLastWriteTime(f)).First();
            
            // Read last 100 lines to avoid payload overload, using FileShare.ReadWrite to avoid locking issues on Windows
            var lines = new List<string>();
            using (var fs = new FileStream(latestFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sr = new StreamReader(fs))
            {
                string? line;
                while ((line = sr.ReadLine()) != null)
                {
                    lines.Add(line);
                }
            }
            var last100Lines = lines.TakeLast(100).ToList();
            
            return Ok(new
            {
                fileName = Path.GetFileName(latestFile),
                lastUpdated = System.IO.File.GetLastWriteTime(latestFile),
                lines = last100Lines
            });
        }
        catch (Exception ex)
        {
            return BadRequest($"Could not read logs: {ex.Message}");
        }
    }
}
