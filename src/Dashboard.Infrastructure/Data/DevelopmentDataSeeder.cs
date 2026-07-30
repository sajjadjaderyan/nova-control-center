using Microsoft.EntityFrameworkCore;
namespace Dashboard.Infrastructure.Data;
/// <summary>Development-only seed data. Disable with Database:SeedDevelopmentUsers=false before production deployment.</summary>
public sealed class DevelopmentDataSeeder(NovaDbContext db, IPasswordHasher hasher)
{
 public async Task SeedAsync(CancellationToken ct=default){var userRole=await db.Roles.SingleAsync(x=>x.Name=="User",ct);var adminRole=await db.Roles.SingleAsync(x=>x.Name=="Admin",ct);await Ensure("admin","Administrator","admin",adminRole,ct);await Ensure("user1","User One","1234",userRole,ct);await Ensure("user2","User Two","1234",userRole,ct);await db.SaveChangesAsync(ct);}
 async Task Ensure(string username,string display,string password,RoleEntity role,CancellationToken ct){if(await db.Users.AnyAsync(x=>x.Username.ToLower()==username.ToLower(),ct))return;var now=DateTimeOffset.UtcNow;var u=new UserEntity{Username=username,DisplayName=display,PasswordHash=hasher.Hash(password),CreatedAt=now,UpdatedAt=now,IsActive=true};u.UserRoles.Add(new UserRoleEntity{User=u,Role=role});db.Users.Add(u);}
}
