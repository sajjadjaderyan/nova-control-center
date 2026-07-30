using Microsoft.EntityFrameworkCore;
namespace Dashboard.Infrastructure.Data;
public sealed record RoleDto(int Id,string Name,int UserCount);
public sealed class RoleAdminService(NovaDbContext db)
{
 public Task<List<RoleDto>> ListAsync(CancellationToken ct)=>db.Roles.OrderBy(x=>x.Name).Select(x=>new RoleDto(x.Id,x.Name,x.UserRoles.Count)).ToListAsync(ct);
 public async Task<RoleDto> CreateAsync(string name,CancellationToken ct){name=name.Trim();if(string.IsNullOrWhiteSpace(name))throw new UserValidationException("Role name is required.","name");if(await db.Roles.AnyAsync(x=>x.Name.ToLower()==name.ToLower(),ct))throw new UserValidationException("Role already exists.","name");var r=new RoleEntity{Name=name,CreatedAt=DateTimeOffset.UtcNow};db.Roles.Add(r);await db.SaveChangesAsync(ct);return new RoleDto(r.Id,r.Name,0);}
 public async Task<RoleDto?> RenameAsync(int id,string name,CancellationToken ct){name=name.Trim();if(string.IsNullOrWhiteSpace(name))throw new UserValidationException("Role name is required.","name");if(await db.Roles.AnyAsync(x=>x.Id!=id&&x.Name.ToLower()==name.ToLower(),ct))throw new UserValidationException("Role already exists.","name");var r=await db.Roles.FindAsync([id],ct);if(r is null)return null;r.Name=name;await db.SaveChangesAsync(ct);return new RoleDto(r.Id,r.Name,await db.UserRoles.CountAsync(x=>x.RoleId==r.Id,ct));}
 public async Task<bool> AssignAsync(int userId,int roleId,CancellationToken ct){var user=await db.Users.Include(x=>x.UserRoles).FirstOrDefaultAsync(x=>x.Id==userId,ct);var role=await db.Roles.FindAsync([roleId],ct);if(user is null||role is null)return false;user.UserRoles.Clear();user.UserRoles.Add(new UserRoleEntity{UserId=user.Id,RoleId=role.Id});await db.SaveChangesAsync(ct);return true;}
}
