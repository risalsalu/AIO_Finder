using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using LocalLeadAi.Application.DTOs.Auth;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Domain.Interfaces;

namespace LocalLeadAi.Application.Services;

public class AuthService : IAuthService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtProvider _jwtProvider;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        IJwtProvider jwtProvider,
        ILogger<AuthService> logger)
    {
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _jwtProvider = jwtProvider;
        _logger = logger;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request)
    {
        if (await _unitOfWork.Users.EmailExistsAsync(request.Email))
        {
            throw new ArgumentException("A user with this email address already exists.");
        }

        // Set role to Admin if it's the first registered user, otherwise standard User
        var allUsers = await _unitOfWork.Users.ListAllAsync();
        var role = allUsers.Count == 0 ? UserRole.Admin : UserRole.User;

        var user = new User
        {
            Email = request.Email,
            FirstName = request.FirstName,
            LastName = request.LastName,
            PasswordHash = _passwordHasher.HashPassword(request.Password),
            Role = role
        };

        var refreshTokenStr = _jwtProvider.GenerateRefreshToken();
        var refreshToken = new RefreshToken
        {
            Id = Guid.Empty,
            UserId = user.Id,
            Token = refreshTokenStr,
            ExpiresAt = DateTime.UtcNow.AddDays(7), // Refresh token expires in 7 days
            IsRevoked = false
        };

        user.RefreshTokens.Add(refreshToken);

        await _unitOfWork.Users.AddAsync(user);
        await _unitOfWork.CompleteAsync();

        var accessToken = _jwtProvider.GenerateToken(user);

        return new AuthResponse
        {
            Id = user.Id,
            Email = user.Email,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Role = user.Role.ToString(),
            AccessToken = accessToken,
            RefreshToken = refreshTokenStr
        };
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request)
    {
        var user = await _unitOfWork.Users.GetWithRefreshTokensAsync(request.Email);
        if (user == null || !_passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
        {
            throw new UnauthorizedAccessException("Invalid email or password.");
        }

        // Generate new tokens
        var accessToken = _jwtProvider.GenerateToken(user);
        var refreshTokenStr = _jwtProvider.GenerateRefreshToken();

        // Revoke existing tokens for cleanliness
        foreach (var oldToken in user.RefreshTokens.Where(t => t.IsActive))
        {
            oldToken.IsRevoked = true;
            oldToken.UpdatedAt = DateTime.UtcNow;
        }

        var newRefreshToken = new RefreshToken
        {
            Id = Guid.Empty,
            UserId = user.Id,
            Token = refreshTokenStr,
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            IsRevoked = false
        };

        user.RefreshTokens.Add(newRefreshToken);
        await _unitOfWork.CompleteAsync();

        return new AuthResponse
        {
            Id = user.Id,
            Email = user.Email,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Role = user.Role.ToString(),
            AccessToken = accessToken,
            RefreshToken = refreshTokenStr
        };
    }

    public async Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request)
    {
        var principal = _jwtProvider.GetPrincipalFromExpiredToken(request.AccessToken);
        if (principal == null)
        {
            throw new UnauthorizedAccessException("Invalid access token.");
        }

        var email = principal.FindFirst(ClaimTypes.Email)?.Value;
        if (string.IsNullOrEmpty(email))
        {
            throw new UnauthorizedAccessException("Invalid token claims.");
        }

        var user = await _unitOfWork.Users.GetWithRefreshTokensAsync(email);
        if (user == null)
        {
            throw new UnauthorizedAccessException("User not found.");
        }

        var savedRefreshToken = user.RefreshTokens.FirstOrDefault(t => t.Token == request.RefreshToken);
        if (savedRefreshToken == null || !savedRefreshToken.IsActive)
        {
            throw new UnauthorizedAccessException("Invalid or expired refresh token.");
        }

        // Revoke old refresh token
        savedRefreshToken.IsRevoked = true;
        savedRefreshToken.UpdatedAt = DateTime.UtcNow;

        // Generate new tokens
        var newAccessToken = _jwtProvider.GenerateToken(user);
        var newRefreshTokenStr = _jwtProvider.GenerateRefreshToken();

        var newRefreshToken = new RefreshToken
        {
            Id = Guid.Empty,
            UserId = user.Id,
            Token = newRefreshTokenStr,
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            IsRevoked = false
        };

        user.RefreshTokens.Add(newRefreshToken);
        await _unitOfWork.CompleteAsync();

        return new AuthResponse
        {
            Id = user.Id,
            Email = user.Email,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Role = user.Role.ToString(),
            AccessToken = newAccessToken,
            RefreshToken = newRefreshTokenStr
        };
    }

    public async Task RevokeTokenAsync(string refreshToken)
    {
        var users = await _unitOfWork.Users.ListAllAsync();
        foreach (var user in users)
        {
            var userWithTokens = await _unitOfWork.Users.GetWithRefreshTokensAsync(user.Email);
            var tokenEntity = userWithTokens?.RefreshTokens.FirstOrDefault(t => t.Token == refreshToken);
            if (tokenEntity != null)
            {
                tokenEntity.IsRevoked = true;
                tokenEntity.UpdatedAt = DateTime.UtcNow;
                await _unitOfWork.CompleteAsync();
                break;
            }
        }
    }

    public async Task<bool> ForgotPasswordAsync(ForgotPasswordRequest request)
    {
        var user = await _unitOfWork.Users.GetByEmailAsync(request.Email);
        if (user == null)
        {
            // For security, don't reveal that the user does not exist
            return true;
        }

        // In a real application, send an email. For now, log the simulated action
        _logger.LogInformation($"[SIMULATION] Password reset requested for {request.Email}. Reset token: 'RESET-TOKEN-123-ABC'");
        await Task.CompletedTask;
        return true;
    }

    public async Task<bool> ResetPasswordAsync(ResetPasswordRequest request)
    {
        var user = await _unitOfWork.Users.GetByEmailAsync(request.Email);
        if (user == null)
        {
            throw new KeyNotFoundException("User not found.");
        }

        if (request.Token != "RESET-TOKEN-123-ABC")
        {
            throw new ArgumentException("Invalid reset token.");
        }

        user.PasswordHash = _passwordHasher.HashPassword(request.NewPassword);
        user.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.CompleteAsync();
        return true;
    }

    public async Task<UserProfileResponse> GetProfileAsync(Guid userId)
    {
        var user = await _unitOfWork.Users.GetByIdAsync(userId);
        if (user == null)
        {
            throw new KeyNotFoundException("User not found.");
        }

        return new UserProfileResponse
        {
            Id = user.Id,
            Email = user.Email,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Role = user.Role.ToString()
        };
    }
}
