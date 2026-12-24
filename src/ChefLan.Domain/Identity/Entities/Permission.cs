namespace ChefLan.Domain.Identity.Entities;

/// <summary>A row per code in the permission catalog, written by migrations only.</summary>
public class Permission
{
    public required string Code { get; set; }

    public required string Name { get; set; }

    public required string Group { get; set; }

    public int Sort { get; set; }
}
