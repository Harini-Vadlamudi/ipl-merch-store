namespace IplStore.Domain.Entities;

public static class Permissions
{
    public const string CatalogueRead = "catalogue:read";
    public const string CatalogueWrite = "catalogue:write";
    public const string CartManage = "cart:manage";
    public const string OrdersCheckout = "orders:checkout";
    public const string OrdersRead = "orders:read";
    public const string RolesManage = "roles:manage";

    public static readonly IReadOnlyList<string> All =
    [
        CatalogueRead, CatalogueWrite, CartManage, OrdersCheckout, OrdersRead, RolesManage
    ];
}

public sealed class Role
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N"); // Partition Key: /id
    public string Name { get; private set; } = string.Empty;
    public HashSet<string> Permissions { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public Role(string id, string name, IEnumerable<string> permissions)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Role name is required.");
        Id = id;
        Name = name.Trim();
        SetPermissions(permissions);
    }

    public void SetPermissions(IEnumerable<string> permissions)
    {
        var valid = permissions.Where(p => Entities.Permissions.All.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList();
        if (valid.Count == 0) throw new ArgumentException("At least one valid permission is required.");
        Permissions = new HashSet<string>(valid, StringComparer.OrdinalIgnoreCase);
    }
}

public sealed class UserAccount
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Email { get; init; } = string.Empty; // Partition Key: /email
    public string FullName { get; init; } = string.Empty;
    public string PasswordHash { get; init; } = string.Empty;
    public List<string> RoleIds { get; private set; } = new();

    public UserAccount(string id, string email, string fullName, string passwordHash, List<string> roleIds)
    {
        Id = id;
        Email = email.Trim().ToLowerInvariant();
        FullName = fullName.Trim();
        PasswordHash = passwordHash;
        RoleIds = roleIds;
    }

    public void AssignRoles(IEnumerable<string> roleIds) => RoleIds = roleIds.Distinct().ToList();
}