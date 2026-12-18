using IplStore.Application.Abstractions;
using IplStore.Application.Contracts;
using IplStore.Application.Exceptions;
using IplStore.Domain.Entities;

namespace IplStore.Application.Services;

public interface IPasswordHasherService
{
    string Hash(string plainPassword);
    bool Verify(string hashedPassword, string plainPassword);
}

public sealed class AuthService(
    IUserRepository users,
    IRoleRepository roles,
    IPasswordHasherService hasher,
    IJwtTokenGenerator jwt)
{
    public async Task<AuthResponse> SignupAsync(SignupRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Email) || !req.Email.Contains('@'))
            throw new DomainValidationException("A valid email address is required.");
        if (string.IsNullOrWhiteSpace(req.FullName))
            throw new DomainValidationException("Full name is required.");
        if (string.IsNullOrWhiteSpace(req.Password) || req.Password.Length < 6)
            throw new DomainValidationException("Password must be at least 6 characters.");

        var normalizedEmail = req.Email.Trim().ToLowerInvariant();
        if (await users.GetByEmailAsync(normalizedEmail, ct) is not null)
            throw new DomainValidationException("An account with this email already exists.");

        var user = new UserAccount(
            Guid.NewGuid().ToString("N"),
            normalizedEmail,
            req.FullName,
            hasher.Hash(req.Password),
            ["role-customer"]);

        await users.CreateAsync(user, ct);
        return await BuildAuthResponseAsync(user, ct);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest req, CancellationToken ct)
    {
        var user = await users.GetByEmailAsync(req.Email?.Trim().ToLowerInvariant() ?? "", ct);
        if (user is null || !hasher.Verify(user.PasswordHash, req.Password ?? ""))
            throw new UnauthorizedException("Invalid email or password.");

        return await BuildAuthResponseAsync(user, ct);
    }

    private async Task<AuthResponse> BuildAuthResponseAsync(UserAccount user, CancellationToken ct)
    {
        var assignedRoles = await roles.GetByIdsAsync(user.RoleIds, ct);
        var permissions = assignedRoles.SelectMany(r => r.Permissions).Distinct().ToList();
        var token = jwt.GenerateToken(user, assignedRoles, permissions);

        return new AuthResponse(
            token,
            user.Id,
            user.Email,
            user.FullName,
            assignedRoles.Select(r => r.Name).ToList(),
            permissions);
    }
}

public sealed class RoleManagementService(IRoleRepository roles, IUserRepository users)
{
    public Task<IReadOnlyList<Role>> GetAllRolesAsync(CancellationToken ct) => roles.GetAllAsync(ct);

    public async Task<Role> CreateRoleAsync(CreateRoleRequest req, CancellationToken ct)
    {
        var role = new Role(Guid.NewGuid().ToString("N"), req.Name, req.Permissions);
        await roles.UpsertAsync(role, ct);
        return role;
    }

    public async Task<Role> UpdateRolePermissionsAsync(string roleId, UpdateRolePermissionsRequest req, CancellationToken ct)
    {
        var role = await roles.GetByIdAsync(roleId, ct)
            ?? throw new NotFoundException($"Role '{roleId}' was not found.");

        role.SetPermissions(req.Permissions);
        await roles.UpsertAsync(role, ct);
        return role;
    }

    public async Task AssignRolesToUserAsync(AssignUserRolesRequest req, CancellationToken ct)
    {
        var user = await users.GetByEmailAsync(req.Email.Trim().ToLowerInvariant(), ct)
            ?? throw new NotFoundException($"User '{req.Email}' was not found.");

        var validRoles = await roles.GetByIdsAsync(req.RoleIds, ct);
        if (validRoles.Count == 0)
            throw new DomainValidationException("At least one valid role ID must be provided.");

        user.AssignRoles(validRoles.Select(r => r.Id));
        await users.UpdateAsync(user, ct);
    }
}