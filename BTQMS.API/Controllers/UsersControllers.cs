using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

// ── Users Controller ──────────────────────────────────────────────────────────
[Route("api/users")]
[Authorize]
public class UsersController : BmsBaseController
{
    private readonly IUserService                    _userSvc;
    private readonly IValidator<CreateUserRequest>   _createValidator;
    private readonly IValidator<ChangePasswordRequest> _pwdValidator;

    public UsersController(IUserService userSvc,
        IValidator<CreateUserRequest>   createValidator,
        IValidator<ChangePasswordRequest> pwdValidator)
    {
        _userSvc         = userSvc;
        _createValidator = createValidator;
        _pwdValidator    = pwdValidator;
    }

    /// <summary>Get all users. Owner only.</summary>
    [HttpGet]
    [Authorize(Roles = "Owner")]
    public async Task<IActionResult> GetAll(
        [FromQuery] bool activeOnly = true,
        CancellationToken ct = default)
    {
        var result = await _userSvc.GetAllAsync(activeOnly, ct);
        return Ok(ApiResponse<List<UserListDto>>.Ok(result));
    }

    /// <summary>Get user by ID. Owner only.</summary>
    [HttpGet("{id:int}")]
    [Authorize(Roles = "Owner")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var result = await _userSvc.GetByIdAsync(id, ct);
        return Ok(ApiResponse<UserDetailDto>.Ok(result));
    }

    /// <summary>Get currently logged-in user profile (any role).</summary>
    [HttpGet("me")]
    public async Task<IActionResult> GetMe(CancellationToken ct)
    {
        var result = await _userSvc.GetByIdAsync(CurrentUserId, ct);
        return Ok(ApiResponse<UserDetailDto>.Ok(result));
    }

    /// <summary>Create a new user. Owner only.</summary>
    [HttpPost]
    [Authorize(Roles = "Owner")]
    public async Task<IActionResult> Create(
        [FromBody] CreateUserRequest req, CancellationToken ct)
    {
        var validation = await _createValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _userSvc.CreateAsync(req, CurrentUserId, ct);
        return CreatedAtAction(nameof(GetById), new { id = result.UserId },
            ApiResponse<UserDetailDto>.Ok(result));
    }

    /// <summary>Update user details. Owner only.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Roles = "Owner")]
    public async Task<IActionResult> Update(int id,
        [FromBody] UpdateUserRequest req, CancellationToken ct)
    {
        var result = await _userSvc.UpdateAsync(id, req, CurrentUserId, ct);
        return Ok(ApiResponse<UserDetailDto>.Ok(result));
    }

    /// <summary>Deactivate a user. Owner only.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Owner")]
    public async Task<IActionResult> Deactivate(int id, CancellationToken ct)
    {
        await _userSvc.DeactivateAsync(id, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok($"User {id} deactivated."));
    }

    /// <summary>Change own password (any role — must know current password).</summary>
    [HttpPost("me/change-password")]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest req, CancellationToken ct)
    {
        var validation = await _pwdValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        await _userSvc.ChangePasswordAsync(CurrentUserId, req, ct);
        return Ok(ApiResponse<string>.Ok("Password changed successfully."));
    }

    /// <summary>Reset another user's password. Owner only.</summary>
    [HttpPost("{id:int}/reset-password")]
    [Authorize(Roles = "Owner")]
    public async Task<IActionResult> ResetPassword(int id,
        [FromBody] ResetPasswordRequest req, CancellationToken ct)
    {
        await _userSvc.ResetPasswordAsync(id, req, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok($"Password reset for user {id}."));
    }

    /// <summary>Unlock a locked-out user. Owner or Manager.</summary>
    [HttpPost("{id:int}/unlock")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Unlock(int id, CancellationToken ct)
    {
        await _userSvc.UnlockAsync(id, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok($"User {id} unlocked."));
    }
}